#!/usr/bin/env bash
# Smoke test for the production image: builds it (or uses the given tag), starts it next to a
# stub API and checks routing, runtime settings and the Docker healthcheck.
# Usage: docker/smoke-test.sh [image-tag]   (default: build happymeal-web:smoke)
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

STUB_IMAGE="caddy:2.11.4-alpine"
CLIENT_ID="smoke-test-client.apps.googleusercontent.com"
suffix="$$-$(date +%s)"
network="happymeal-smoke-$suffix"
api="happymeal-smoke-api-$suffix"
web="happymeal-smoke-web-$suffix"
web_empty="happymeal-smoke-web-empty-$suffix"
image="${1:-}"

cleanup() {
  local status=$?
  if [ "$status" -ne 0 ]; then
    for c in "$api" "$web" "$web_empty"; do
      if docker inspect "$c" >/dev/null 2>&1; then
        echo "--- logs of $c ---"
        docker logs "$c" 2>&1 | tail -n 40 || true
      fi
    done
  fi
  docker rm -f "$web" "$web_empty" "$api" >/dev/null 2>&1 || true
  docker network rm "$network" >/dev/null 2>&1 || true
  if [ "$status" -ne 0 ]; then echo "SMOKE TEST FAILED"; else echo "SMOKE TEST PASSED"; fi
}
trap cleanup EXIT

fail() { echo "FAIL: $*" >&2; exit 1; }

# fetch <container> <path>: sets STATUS, HEADERS and BODY (wget runs inside the container).
fetch() {
  local out
  out=$(docker exec "$1" sh -c "rm -f /tmp/body; wget -q -S -O /tmp/body 'http://127.0.0.1:80$2' 2>/tmp/headers; cat /tmp/headers; echo '--BODY--'; cat /tmp/body") || true
  HEADERS="${out%%--BODY--*}"
  BODY="${out#*--BODY--}"
  STATUS=$(printf '%s\n' "$HEADERS" | sed -n 's/^ *HTTP\/[0-9.]* \([0-9]*\).*/\1/p' | tail -n 1)
}

expect_page() {
  fetch "$web" "$1"
  [ "$STATUS" = "200" ] || fail "$1 returned status '${STATUS:-none}', expected 200"
  case "$BODY" in *app-root*) ;; *) fail "$1 did not return the app page (no app-root)";; esac
  echo "ok: $1 serves the app"
}

if [ -z "$image" ]; then
  image="happymeal-web:smoke"
  echo "Building $image ..."
  docker build -t "$image" .
fi

docker network create "$network" >/dev/null

echo "Starting stub API ..."
stub_caddyfile=$'{\n\tadmin off\n}\n:8080 {\n\thandle /api/recipes {\n\t\trespond "STUB-API-RECIPES" 200\n\t}\n\thandle /health {\n\t\trespond "STUB-API-HEALTH" 200\n\t}\n\thandle /.well-known/* {\n\t\trespond "STUB-API-WELL-KNOWN" 200\n\t}\n}\n'
docker run -d --name "$api" --network "$network" --network-alias api \
  -e STUB_CADDYFILE="$stub_caddyfile" --entrypoint sh "$STUB_IMAGE" \
  -c 'printf "%s" "$STUB_CADDYFILE" > /tmp/Caddyfile && exec caddy run --config /tmp/Caddyfile --adapter caddyfile' >/dev/null

echo "Starting web image $image ..."
docker run -d --name "$web" --network "$network" -e WEB_HOST=:80 -e "GOOGLE_CLIENT_ID=$CLIENT_ID" "$image" >/dev/null
docker run -d --name "$web_empty" --network "$network" -e WEB_HOST=:80 "$image" >/dev/null

# Wait until the proxy and stub answer before the checks.
for _ in $(seq 1 30); do
  fetch "$web" /api/recipes
  [ "$STATUS" = "200" ] && break
  sleep 1
done

expect_page /
expect_page /recipes/abc

fetch "$web" /api/recipes
[ "$STATUS" = "200" ] || fail "/api/recipes returned status '${STATUS:-none}', expected 200"
case "$BODY" in *STUB-API-RECIPES*) echo "ok: /api/recipes reaches the API";; *) fail "/api/recipes did not return the stub API body";; esac

# No container answers to the name menuplanning here: the service is optional, so Caddy must
# have started anyway and answer 502 only on its paths.
for path in /api/menus /api/menus/recipes; do
  fetch "$web" "$path"
  [ "$STATUS" = "502" ] || fail "$path returned status '${STATUS:-none}', expected 502 with menuplanning missing"
  case "$BODY" in *STUB-API-RECIPES*) fail "$path reached the API; it must go to menuplanning";; esac
  echo "ok: $path answers 502 with menuplanning missing"
done
fetch "$web" /healthz
[ "$STATUS" = "200" ] || fail "/healthz returned status '${STATUS:-none}' with menuplanning missing, expected 200"
echo "ok: /healthz answers with menuplanning missing"

fetch "$web" /health
case "$BODY" in *STUB-API-HEALTH*) fail "/health reached the API health endpoint; it must not be proxied";; esac
echo "ok: /health is not forwarded to the API"

# The key documents are for services inside the server only.
for path in /.well-known/openid-configuration /.well-known/jwks.json; do
  # The stub must answer them, or the check below could never fail.
  stub_body=$(docker exec "$api" wget -q -O - "http://127.0.0.1:8080$path") || fail "the stub API does not answer $path"
  case "$stub_body" in *STUB-API-WELL-KNOWN*) ;; *) fail "the stub API did not return its marker for $path";; esac
  fetch "$web" "$path"
  [ -n "$STATUS" ] || fail "$path got no response from the web container"
  case "$BODY" in *STUB-API-WELL-KNOWN*) fail "$path reached the API; it must not be proxied";; esac
  echo "ok: $path is not forwarded to the API"
done

fetch "$web" /runtime-config.js
[ "$STATUS" = "200" ] || fail "/runtime-config.js returned status '${STATUS:-none}', expected 200"
case "$BODY" in *"$CLIENT_ID"*) ;; *) fail "/runtime-config.js does not contain the given GOOGLE_CLIENT_ID";; esac
printf '%s\n' "$HEADERS" | grep -qi '^ *Cache-Control: *no-store' || fail "/runtime-config.js is missing Cache-Control: no-store"
echo "ok: /runtime-config.js has the client id and is not cached"

fetch "$web_empty" /runtime-config.js
[ "$STATUS" = "200" ] || fail "/runtime-config.js (no client id) returned status '${STATUS:-none}', expected 200"
case "$BODY" in *__HAPPYMEAL_GOOGLE_CLIENT_ID__*) fail "/runtime-config.js defines a client id although none was given";; esac
echo "ok: without GOOGLE_CLIENT_ID the runtime config defines nothing"

echo "Waiting for the container to become healthy ..."
health=""
for _ in $(seq 1 60); do
  health=$(docker inspect --format '{{.State.Health.Status}}' "$web")
  [ "$health" = "healthy" ] && break
  sleep 2
done
[ "$health" = "healthy" ] || fail "container did not become healthy (status: $health)"
echo "ok: container is healthy"
