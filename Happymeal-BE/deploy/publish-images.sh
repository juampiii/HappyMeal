#!/bin/bash
set -euo pipefail
[[ $# == 1 && $1 =~ ^[0-9a-f]{40}$ ]] || exit 2
sha=$1
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
error_file=$(mktemp)
trap 'rm -f -- "$error_file"' EXIT
for component in api migrate web recognizer menuplanning menuplanning-migrate otel-collector tempo loki grafana; do
  image="ghcr.io/juampiii/happymeal-$component:sha-$sha"
  if docker manifest inspect "$image" >/dev/null 2>"$error_file"; then
    echo "Already published, preserving $image"
    continue
  fi
  # Fail closed on authentication, network and registry failures; only absence
  # permits a build. A partial publication can be retried without replacing what exists.
  if ! grep -Eiq 'manifest unknown|no such manifest|not found' "$error_file"; then
    echo "Cannot establish whether $image exists; refusing to overwrite" >&2
    cat "$error_file" >&2
    exit 1
  fi
  # api and migrate are stages of the recipe book Dockerfile (RecipeBook/Dockerfile) and menuplanning and
  # menuplanning-migrate of MenuPlanning/Dockerfile; web and recognizer are the default (final) stage of their
  # own Dockerfile. The four observability images (otel-collector, tempo, loki and grafana) are the only
  # stage of the Dockerfile in their folder under deploy/observability, which is also their build context.
  context=$root/Happymeal-BE
  dockerfile=(--file "$context/RecipeBook/Dockerfile")
  target=(--target final)
  [[ $component != migrate ]] || target=(--target migrate)
  if [[ $component == menuplanning || $component == menuplanning-migrate ]]; then
    dockerfile=(--file "$context/MenuPlanning/Dockerfile")
    [[ $component == menuplanning ]] || target=(--target migrate)
  fi
  if [[ $component == web ]]; then
    context=$root/Happymeal-FE
    dockerfile=()
    target=()
  elif [[ $component == recognizer ]]; then
    context=$root/Happymeal-Recognizer
    dockerfile=()
    target=()
  elif [[ $component =~ ^(otel-collector|tempo|loki|grafana)$ ]]; then
    context=$root/Happymeal-BE/deploy/observability/$component
    dockerfile=()
    target=()
  fi
  docker buildx build --platform linux/amd64 "${dockerfile[@]}" "${target[@]}" \
    --label "org.opencontainers.image.source=https://github.com/juampiii/HappyMeal" \
    --label "org.opencontainers.image.revision=$sha" \
    --tag "$image" --push "$context"
done
