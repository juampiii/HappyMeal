#!/bin/bash
# Run ONLY inside the disposable container described in README.md: it installs a stub of docker over the
# system and runs the real publish-images.sh. Nothing reaches a registry.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2
install -d /usr/local/bin
sha=$(printf 'a%.0s' {1..40})
refute() {
  if "$@"; then echo "Unexpected success: $*" >&2; exit 1; fi
}

cat > /usr/local/bin/docker <<'MOCK'
#!/bin/bash
set -eu
echo "$*" >> /publish-calls
scenario=$(cat /publish-scenario)
if [[ $1 == manifest ]]; then
  case "$scenario" in
    existing) exit 0 ;;
    partial) [[ $* != *happymeal-api:* ]] || exit 0 ;;
    unavailable) echo 'registry connection refused' >&2; exit 1 ;;
  esac
  echo 'no such manifest' >&2
  exit 1
fi
[[ $1 == buildx && $2 == build ]]
MOCK
chmod 755 /usr/local/bin/docker
for scenario in missing partial existing; do
  echo "$scenario" > /publish-scenario
  : > /publish-calls
  bash /source/publish-images.sh "$sha" >/test-output
  count=$(grep -c '^buildx build ' /publish-calls || true)
  # Searched in a variable: a pipe into grep -q could kill the first grep with SIGPIPE under pipefail.
  builds=$(grep '^buildx build ' /publish-calls || true)
  case "$scenario" in
    missing)
      [[ $count == 10 ]]
      grep -q 'happymeal-web:.* [^ ]*/Happymeal-FE$' <<< "$builds"
      grep -q "ghcr.io/juampiii/happymeal-recognizer:sha-$sha --push [^ ]*/Happymeal-Recognizer$" <<< "$builds"
      refute grep -q -- '--target .*happymeal-recognizer:' /publish-calls
      [[ $(grep -c ' [^ ]*/Happymeal-BE$' <<< "$builds") == 4 ]]
      # The menu service images are two stages of its own Dockerfile.
      grep -q -- "--file [^ ]*/MenuPlanning/Dockerfile --target final .*--tag ghcr.io/juampiii/happymeal-menuplanning:sha-$sha --push [^ ]*/Happymeal-BE$" <<< "$builds"
      grep -q -- "--file [^ ]*/MenuPlanning/Dockerfile --target migrate .*--tag ghcr.io/juampiii/happymeal-menuplanning-migrate:sha-$sha --push [^ ]*/Happymeal-BE$" <<< "$builds"
      grep -q -- "--file [^ ]*/RecipeBook/Dockerfile --target migrate .*--tag ghcr.io/juampiii/happymeal-migrate:sha-$sha " <<< "$builds"
      # The observability images are built from their own folder, with the Dockerfile in it, the same labels and platform.
      for component in otel-collector tempo loki grafana; do
        grep -q -- "--platform linux/amd64 --label org.opencontainers.image.source=https://github.com/juampiii/HappyMeal --label org.opencontainers.image.revision=$sha --tag ghcr.io/juampiii/happymeal-$component:sha-$sha --push [^ ]*/Happymeal-BE/deploy/observability/$component$" <<< "$builds"
      done
      refute grep -Eq -- '--target .*happymeal-(otel-collector|tempo|loki|grafana):' /publish-calls
      refute grep -q -- '--file .*observability' /publish-calls ;;
    partial)
      [[ $count == 9 ]]
      grep -q 'happymeal-grafana:.* [^ ]*/deploy/observability/grafana$' <<< "$builds"
      refute grep -q 'happymeal-api:' <<< "$builds"
      grep -q 'happymeal-recognizer:.* [^ ]*/Happymeal-Recognizer$' <<< "$builds"
      grep -q 'happymeal-migrate:.* [^ ]*/Happymeal-BE$' <<< "$builds"
      grep -q 'happymeal-web:.* [^ ]*/Happymeal-FE$' <<< "$builds" ;;
    existing) [[ $count == 0 ]] ;;
  esac
done
echo unavailable > /publish-scenario
: > /publish-calls
if bash /source/publish-images.sh "$sha" >/test-output 2>&1; then exit 1; fi
refute grep -q '^buildx build ' /publish-calls
echo 'PASS: publication preserves commit tags, retries partial uploads and fails closed on registry errors'
