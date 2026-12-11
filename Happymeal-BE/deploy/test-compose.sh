#!/bin/bash
# Checks the deployment Compose with locally built images and throwaway secrets:
# 1. `docker compose up --wait` from an empty project ends with every long-running service healthy and the
#    one-shot services (menuplanning-db and both migrations) completed successfully.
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
long_running=(postgres api web recognizer menuplanning rabbitmq)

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
  esac
  echo "Building $image ..."
  docker build "${args[@]}" --tag "$image" "$context"
}
for component in api migrate web recognizer menuplanning menuplanning-migrate; do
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
EOF
)

[[ -z $(compose ps -a -q) ]] || fail "project $project already has containers"
[[ -z $(docker volume ls -q --filter "label=com.docker.compose.project=$project") ]] ||
  fail "project $project already has volumes"
compose config --quiet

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
