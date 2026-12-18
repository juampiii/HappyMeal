#!/bin/bash
# Checks the deployment Compose with locally built images and throwaway secrets:
# 0. Without GRAFANA_ADMIN_PASSWORD, `docker compose config` fails and names the variable.
# 1. `docker compose up --wait` from an empty project ends with every long-running service healthy (the four
#    of the observability stack too) and the one-shot services (menuplanning-db and both migrations)
#    completed successfully. Only Grafana publishes a port of the stack, on 127.0.0.1:3300; nothing depends on
#    the stack; the three services that send telemetry have the OpenTelemetry variables.
# 2. With the recipe book migration made to fail, `up --wait` fails and the API container is never started.
# Usage: test-compose.sh [tag]   (default: ci). Images ghcr.io/juampiii/happymeal-*:<tag> missing locally are
# built first. The project and its volumes are removed at the end, whatever the result. Never run it on the
# server: it refuses to start if a happymeal-postgres container exists.
set -euo pipefail
[[ $# -le 1 ]] || { echo "Usage: $0 [tag]" >&2; exit 2; }
tag=${1:-ci}
[[ $tag =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || { echo "Invalid image tag: $tag" >&2; exit 2; }
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
compose_file=$root/Happymeal-BE/deploy/compose.testing.yml
project=happymeal-compose-test
one_shot=(migrate menuplanning-db menuplanning-migrate)
observability=(otel-collector tempo loki grafana)
long_running=(postgres api web recognizer menuplanning rabbitmq "${observability[@]}")

fail() { echo "FAIL: $*" >&2; exit 1; }

# Build what is missing, with the same Dockerfiles and stages as publish-images.sh.
build_image() {
  local component=$1 image=ghcr.io/juampiii/happymeal-$1:$tag
  if docker image inspect "$image" >/dev/null 2>&1; then
    echo "Using local $image"
    return 0
  fi
  local context=$root/Happymeal-BE args=()
  case $component in
    api) args=(--file "$context/RecipeBook/Dockerfile" --target final) ;;
    migrate) args=(--file "$context/RecipeBook/Dockerfile" --target migrate) ;;
    menuplanning) args=(--file "$context/MenuPlanning/Dockerfile" --target final) ;;
    menuplanning-migrate) args=(--file "$context/MenuPlanning/Dockerfile" --target migrate) ;;
    web) context=$root/Happymeal-FE ;;
    recognizer) context=$root/Happymeal-Recognizer ;;
    otel-collector | tempo | loki | grafana) context=$root/Happymeal-BE/deploy/observability/$component ;;
  esac
  echo "Building $image ..."
  docker build "${args[@]}" --tag "$image" "$context"
}
for component in api migrate web recognizer menuplanning menuplanning-migrate otel-collector tempo loki grafana; do
  build_image "$component"
done

if docker container inspect happymeal-postgres >/dev/null 2>&1; then
  fail 'a happymeal-postgres container already exists; this test needs that name and never touches it'
fi

work=$(mktemp -d)
compose() { docker compose --project-name "$project" --env-file "$work/test.env" -f "$compose_file" "$@"; }

cleanup() {
  local status=$?
  if [[ -f $work/test.env ]]; then
    if [[ $status -ne 0 ]]; then
      compose ps -a || true
      compose logs --no-color --tail 40 || true
    fi
    compose down --volumes --remove-orphans --timeout 10 >/dev/null 2>&1 || true
  fi
  rm -rf -- "$work"
  if [[ $status -ne 0 ]]; then echo 'COMPOSE TEST FAILED'; else echo 'COMPOSE TEST PASSED'; fi
}
trap cleanup EXIT

# Throwaway secrets, generated for this run only and never printed.
(
  umask 077
  jwt_key=$(openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 | tr -d '\n')
  cat > "$work/test.env" <<EOF
HAPPYMEAL_TAG=$tag
POSTGRES_PASSWORD=$(openssl rand -hex 24)
MENUPLANNING_DB_PASSWORD=$(openssl rand -hex 24)
RABBITMQ_PASSWORD=$(openssl rand -hex 24)
JWT_PRIVATE_KEY=$jwt_key
GOOGLE_CLIENT_ID=compose-test-client.apps.googleusercontent.com
HOUSEHOLD_MEMBER_1=member-one@example.com
HOUSEHOLD_MEMBER_2=member-two@example.com
WEB_HOST=:80
GRAFANA_ADMIN_PASSWORD=$(openssl rand -hex 24)
EOF
)

[[ -z $(compose ps -a -q) ]] || fail "project $project already has containers"
[[ -z $(docker volume ls -q --filter "label=com.docker.compose.project=$project") ]] ||
  fail "project $project already has volumes"
compose config --quiet

echo '--- Scenario 0: a missing GRAFANA_ADMIN_PASSWORD fails the rendering'
grep -v '^GRAFANA_ADMIN_PASSWORD=' "$work/test.env" > "$work/no-grafana.env"
if error=$(docker compose --project-name "$project" --env-file "$work/no-grafana.env" -f "$compose_file" config --quiet 2>&1); then
  fail 'docker compose config succeeded without GRAFANA_ADMIN_PASSWORD'
fi
[[ $error == *'required variable GRAFANA_ADMIN_PASSWORD is missing a value'* ]] ||
  fail "the error does not name GRAFANA_ADMIN_PASSWORD: $error"
echo 'ok: the error names GRAFANA_ADMIN_PASSWORD'

# container_state <service>: prints "<status> <health> <exit code> <started at>" of its only container.
container_state() {
  local id
  id=$(compose ps -a -q "$1")
  [[ -n $id && $id != *$'\n'* ]] || { echo missing; return 0; }
  docker inspect --format '{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}} {{.State.ExitCode}} {{.State.StartedAt}}' "$id"
}

echo '--- Scenario 1: up --wait from an empty project'
compose up --wait --wait-timeout 300
for service in "${long_running[@]}"; do
  read -r status health _ _ <<< "$(container_state "$service")"
  [[ $status == running && $health == healthy ]] || fail "$service is $status/$health, expected running/healthy"
  echo "ok: $service is running and healthy"
done
for service in "${one_shot[@]}"; do
  read -r status _ code _ <<< "$(container_state "$service")"
  [[ $status == exited && $code == 0 ]] || fail "$service is $status with exit code $code, expected exited 0"
  echo "ok: $service completed successfully"
done

# The stack: published ports, memory limits and who depends on it.
for service in "${observability[@]}"; do
  id=$(compose ps -a -q "$service")
  ports=$(docker inspect --format '{{range $port, $bindings := .HostConfig.PortBindings}}{{$port}}={{range $bindings}}{{.HostIp}}:{{.HostPort}} {{end}}{{end}}' "$id")
  if [[ $service == grafana ]]; then
    [[ $ports == '3000/tcp=127.0.0.1:3300 ' ]] || fail "grafana publishes '$ports', expected 3000/tcp=127.0.0.1:3300"
  else
    [[ -z $ports ]] || fail "$service publishes '$ports', expected no port"
  fi
done
echo 'ok: only grafana publishes a port, on 127.0.0.1:3300'
declare -A memory=([otel-collector]=134217728 [tempo]=402653184 [loki]=402653184 [grafana]=536870912)
for service in "${observability[@]}"; do
  limit=$(docker inspect --format '{{.HostConfig.Memory}}' "$(compose ps -a -q "$service")")
  [[ $limit == "${memory[$service]}" ]] || fail "$service has memory limit $limit, expected ${memory[$service]}"
done
echo 'ok: memory limits of the stack'
for service in "${long_running[@]}" "${one_shot[@]}"; do
  depends=$(docker inspect --format '{{index .Config.Labels "com.docker.compose.depends_on"}}' "$(compose ps -a -q "$service")")
  for name in "${observability[@]}"; do
    [[ $depends != *"$name"* ]] || fail "$service depends on $name"
  done
done
echo 'ok: nothing depends on the stack'
declare -A telemetry=([api]=happymeal-recipebook [menuplanning]=happymeal-menuplanning [recognizer]=happymeal-recognizer)
for service in "${!telemetry[@]}"; do
  env=$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$(compose ps -a -q "$service")")
  for expected in "OTEL_SERVICE_NAME=${telemetry[$service]}" OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4318 \
    OTEL_EXPORTER_OTLP_PROTOCOL=http/protobuf OTEL_TRACES_SAMPLER=parentbased_traceidratio OTEL_TRACES_SAMPLER_ARG=1.0; do
    grep -qxF -- "$expected" <<< "$env" || fail "$service lacks $expected"
  done
done
echo 'ok: api, menuplanning and recognizer have the OpenTelemetry variables'
compose down --volumes --remove-orphans --timeout 10

echo '--- Scenario 2: a failing migration stops up --wait before the API starts'
# Only migrate gets a wrong database password, so the recipe book migration cannot connect.
cat > "$work/failing-migration.yml" <<'EOF'
services:
  migrate:
    command: [--connection, "Host=postgres;Port=5432;Database=happymeal;Username=happymeal;Password=wrong-password"]
EOF
if compose -f "$work/failing-migration.yml" up --wait --wait-timeout 300; then
  fail 'up --wait succeeded although the migration fails'
fi
echo 'ok: up --wait failed'
read -r status _ code _ <<< "$(container_state migrate)"
[[ $status == exited && $code != 0 ]] || fail "migrate is $status with exit code $code, expected a failed exit"
echo "ok: migrate exited with code $code"
read -r status _ _ started <<< "$(container_state api)"
if [[ $status != missing ]]; then
  [[ $status == created && $started == 0001-01-01T00:00:00Z ]] ||
    fail "api is $status (started at $started), expected never started"
fi
echo "ok: api was never started ($status)"
