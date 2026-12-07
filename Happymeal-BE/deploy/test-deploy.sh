#!/bin/bash
# Run ONLY inside the disposable container described in README.md.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2
install -d /etc/happymeal /usr/local/bin /usr/local/sbin
touch /etc/happymeal/runtime.env /etc/happymeal/compose.testing.yml
cp /source/happymeal-deploy /usr/local/sbin/happymeal-deploy
chmod 755 /usr/local/sbin/happymeal-deploy
cat > /usr/local/bin/docker <<'MOCK'
#!/bin/bash
set -eu
printf '%s\n' "$*" >> /calls
scenario=$(cat /scenario)
case "$*" in
  *'inspect -f {{.State.Health.Status}} web-container')
    [[ $scenario != web-unhealthy && $scenario != web-and-recognizer-fail ]] && echo healthy || echo starting ;;
  *'inspect -f {{.State.Health.Status}} recognizer-container')
    [[ $scenario != recognizer-unhealthy ]] && echo healthy || echo unhealthy ;;
  *'inspect -f {{.State.Health.Status}} rabbitmq-container')
    case $scenario in
      rabbitmq-unhealthy) echo unhealthy ;;
      # Healthy only on the 45th check, 90 seconds after the start.
      rabbitmq-slow) (( $(grep -c 'rabbitmq-container$' /calls) >= 45 )) && echo healthy || echo starting ;;
      *) echo healthy ;;
    esac ;;
  *'inspect -f {{.State.Health.Status}}'*) echo healthy ;;
  *'inspect -f {{.State.Running}}'*) echo true ;;
  *'inspect -f {{.Config.Image}}'*) echo happymeal-api:previous ;;
  *' ps -a -q api') echo previous-container ;;
  *' pull api migrate web') [[ $scenario != pull-fail && $scenario != web-image-missing ]] ;;
  *' ps -q web') echo web-container ;;
  # Web may only start once the API is recorded as current and recovery is cleared.
  *' up -d --no-deps --pull never web')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != web-up-fail ]] ;;
  # The recognizer is only handled once the API is recorded as current and recovery is cleared.
  *' pull recognizer')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != recognizer-pull-hangs ]] || exec /bin/sleep 30
    [[ $scenario != recognizer-image-missing ]] ;;
  *' up -d --no-deps --pull never recognizer')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != recognizer-up-fail && $scenario != web-and-recognizer-fail ]] ;;
  *' ps -q recognizer') echo recognizer-container ;;
  # RabbitMQ is only handled once the API is recorded as current and recovery is cleared.
  *' pull rabbitmq')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != rabbitmq-pull-hangs ]] || exec /bin/sleep 30
    [[ $scenario != rabbitmq-image-missing ]] ;;
  *' up -d --no-deps --pull never rabbitmq')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != rabbitmq-up-fail ]] ;;
  *' ps -q rabbitmq') echo rabbitmq-container ;;
  *' exec -T postgres pg_dump '*) [[ $scenario != backup-fail ]]; echo dump ;;
  *' exec -T postgres pg_restore --list') cat >/dev/null ;;
  *' run --rm --no-deps migrate') [[ $scenario != migration-fail ]] ;;
esac
MOCK
cat > /usr/local/bin/curl <<'MOCK'
#!/bin/sh
[ "$(cat /scenario)" != health-fail ]
MOCK
printf '#!/bin/sh\nexit 0\n' > /usr/local/bin/sleep
# Only the recognizer and RabbitMQ pulls are time-limited. Check the requested limit and shorten it.
cat > /usr/local/bin/timeout <<'MOCK'
#!/bin/bash
set -eu
printf '%s\n' "$*" >> /timeout-calls
[[ $1 == --kill-after=10s && $2 == 180s ]]
shift 2
exec /usr/bin/timeout --kill-after=1s 3s "$@"
MOCK
chmod 755 /usr/local/bin/{docker,curl,sleep,timeout}
sha=$(printf 'a%.0s' {1..40})
reset_case() {
  rm -rf /var/lib/happymeal-deploy/state /var/backups/happymeal
  : > /calls
  : > /timeout-calls
  echo "$1" > /scenario
}
refute() {
  if "$@"; then echo "Unexpected success: $*" >&2; exit 1; fi
}
expect_fail() {
  if /usr/local/sbin/happymeal-deploy "$@" >/test-output 2>&1; then
    echo 'Expected deployment failure' >&2; exit 1
  fi
}
reset_case success
# Scheduled backups (deploy/backup) live in a subfolder that this retention must not touch.
scheduled=/var/backups/happymeal/scheduled/happymeal
install -d "$scheduled"
for day in 1 2 3 4 5; do : > "$scheduled/2020010${day}T000000000000000.dump"; done
for run in 1 2 3 4; do /usr/local/sbin/happymeal-deploy "$sha" "$run" >/test-output; done
[[ $(find /var/backups/happymeal -maxdepth 1 -name '*.dump' | wc -l) == 3 ]]
[[ $(find "$scheduled" -name '*.dump' | wc -l) == 5 ]]
[[ -f /var/lib/happymeal-deploy/state/current ]]
[[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
: > /calls
expect_fail "$sha" 3
[[ ! -s /calls ]]
expect_fail '../invalid' 5
[[ ! -s /calls ]]
echo 'PASS: success, retention, stale runs and input validation'

reset_case success
/usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
grep -q ' pull api migrate web$' /calls
api_up=$(grep -n ' up -d --no-deps --pull never api$' /calls | cut -d: -f1)
web_up=$(grep -n ' up -d --no-deps --pull never web$' /calls | cut -d: -f1)
web_health=$(grep -n 'inspect -f {{.State.Health.Status}} web-container$' /calls | head -1 | cut -d: -f1)
[[ -n $api_up && -n $web_up && -n $web_health ]]
(( api_up < web_up && web_up < web_health ))
[[ -f /var/lib/happymeal-deploy/state/current ]]
[[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
grep -q 'Deployment healthy' /test-output
echo 'PASS: web is pulled with the other images and started after the API is verified'

recognizer_pull=$(grep -n ' pull recognizer$' /calls | cut -d: -f1)
recognizer_up=$(grep -n ' up -d --no-deps --pull never recognizer$' /calls | cut -d: -f1)
recognizer_health=$(grep -n 'inspect -f {{.State.Health.Status}} recognizer-container$' /calls | head -1 | cut -d: -f1)
[[ -n $recognizer_pull && -n $recognizer_up && -n $recognizer_health ]]
(( web_health < recognizer_pull && recognizer_pull < recognizer_up && recognizer_up < recognizer_health ))
echo 'PASS: recognizer is pulled, started and checked after the API is verified'

rabbitmq_pull=$(grep -n ' pull rabbitmq$' /calls | cut -d: -f1)
rabbitmq_up=$(grep -n ' up -d --no-deps --pull never rabbitmq$' /calls | cut -d: -f1)
rabbitmq_health=$(grep -n 'inspect -f {{.State.Health.Status}} rabbitmq-container$' /calls | head -1 | cut -d: -f1)
[[ -n $rabbitmq_pull && -n $rabbitmq_up && -n $rabbitmq_health ]]
(( api_up < rabbitmq_pull && rabbitmq_pull < rabbitmq_up && rabbitmq_up < rabbitmq_health ))
echo 'PASS: a healthy RabbitMQ is pulled, started and checked after the API is verified'

[[ $(wc -l < /timeout-calls) == 2 ]]
grep -q '^--kill-after=10s 180s docker compose .* pull recognizer$' /timeout-calls
grep -q '^--kill-after=10s 180s docker compose .* pull rabbitmq$' /timeout-calls
echo 'PASS: only the recognizer and RabbitMQ pulls have a time limit'

reset_case rabbitmq-slow
/usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
grep -q 'Deployment healthy' /test-output
echo 'PASS: a RabbitMQ that takes long to become healthy is waited for'

for scenario in web-up-fail web-unhealthy; do
  reset_case "$scenario"
  expect_fail "$sha" 1
  grep -q 'API deployed and healthy; web' /test-output
  grep -q 'rerun the same commit' /test-output
  [[ -f /var/lib/happymeal-deploy/state/current ]]
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  refute grep -q '^start ' /calls
  # A web failure does not prevent the recognizer from being deployed.
  grep -q ' up -d --no-deps --pull never recognizer$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} recognizer-container$' /calls
  refute grep -q 'recognizer' /test-output
  grep -q 'inspect -f {{.State.Health.Status}} rabbitmq-container$' /calls
  # The same commit and run can be retried, and later runs are not blocked.
  echo success > /scenario
  /usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
  /usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  echo "PASS: $scenario keeps the API deployed, needs no recovery and allows retries and later runs"
done

for scenario in recognizer-image-missing recognizer-pull-hangs recognizer-up-fail recognizer-unhealthy; do
  case $scenario in
    recognizer-image-missing|recognizer-pull-hangs) message='recognizer image could not be pulled' ;;
    recognizer-up-fail) message='recognizer failed to start' ;;
    recognizer-unhealthy) message='recognizer did not become healthy' ;;
  esac
  reset_case "$scenario"
  expect_fail "$sha" 1
  grep -q "API deployed and healthy; $message for $sha; rerun the same commit to retry" /test-output
  refute grep -q 'Deployment healthy' /test-output
  # API and web are fully deployed regardless of the recognizer.
  grep -q ' up -d --no-deps --pull never api$' /calls
  grep -q ' up -d --no-deps --pull never web$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} web-container$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} rabbitmq-container$' /calls
  if [[ $scenario == recognizer-image-missing || $scenario == recognizer-pull-hangs ]]; then
    refute grep -q ' up -d --no-deps --pull never recognizer$' /calls
  fi
  [[ -f /var/lib/happymeal-deploy/state/current ]]
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  refute grep -q '^start ' /calls
  echo success > /scenario
  /usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
  grep -q 'Deployment healthy' /test-output
  /usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  echo "PASS: $scenario keeps API and web deployed, needs no recovery and allows retries and later runs"
done

for scenario in rabbitmq-image-missing rabbitmq-pull-hangs rabbitmq-up-fail rabbitmq-unhealthy; do
  case $scenario in
    rabbitmq-image-missing|rabbitmq-pull-hangs) message='rabbitmq image could not be pulled' ;;
    rabbitmq-up-fail) message='rabbitmq failed to start' ;;
    rabbitmq-unhealthy) message='rabbitmq did not become healthy' ;;
  esac
  reset_case "$scenario"
  expect_fail "$sha" 1
  grep -q "API deployed and healthy; $message for $sha; rerun the same commit to retry" /test-output
  refute grep -q 'Deployment healthy' /test-output
  # API, web and recognizer are fully deployed regardless of RabbitMQ.
  grep -q ' up -d --no-deps --pull never api$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} web-container$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} recognizer-container$' /calls
  if [[ $scenario == rabbitmq-image-missing || $scenario == rabbitmq-pull-hangs ]]; then
    refute grep -q ' up -d --no-deps --pull never rabbitmq$' /calls
  fi
  [[ -f /var/lib/happymeal-deploy/state/current ]]
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  refute grep -q '^start ' /calls
  echo success > /scenario
  /usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
  grep -q 'Deployment healthy' /test-output
  /usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  echo "PASS: $scenario keeps API, web and recognizer deployed, needs no recovery and allows retries and later runs"
done

reset_case web-and-recognizer-fail
expect_fail "$sha" 1
grep -q 'API deployed and healthy; web did not become healthy' /test-output
grep -q 'API deployed and healthy; recognizer failed to start' /test-output
[[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
echo 'PASS: web and recognizer failures are both reported'

reset_case web-image-missing
expect_fail "$sha" 1
grep -q ' pull api migrate web$' /calls
refute grep -q ' stop ' /calls
echo 'PASS: missing web image does not stop API'

reset_case pull-fail
expect_fail "$sha" 1
refute grep -q ' stop ' /calls
echo 'PASS: failed download does not stop API'

reset_case backup-fail
expect_fail "$sha" 1
grep -q '^start previous-container$' /calls
refute grep -q ' run --rm' /calls
[[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
echo 'PASS: failed backup restarts previous API without migrations'

for scenario in migration-fail health-fail; do
  reset_case "$scenario"
  expect_fail "$sha" 1
  [[ -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  refute grep -q '^start ' /calls
  : > /calls
  expect_fail "$sha" 2
  [[ ! -s /calls ]]
  echo "PASS: $scenario requires recovery and blocks subsequent deployments"
done

cat > /usr/local/bin/sudo <<'MOCK'
#!/bin/sh
printf '%s\n' "$*" > /sudo-call
MOCK
# Dispatch uses the absolute system sudo path.
cp /usr/local/bin/sudo /usr/bin/sudo
chmod 755 /usr/bin/sudo
SSH_ORIGINAL_COMMAND="deploy $sha 5" bash /source/happymeal-ssh-dispatch
grep -q -- "-n /usr/local/sbin/happymeal-deploy $sha 5" /sudo-call
rm /sudo-call
for command in "deploy $sha 5; id" "deploy $sha 5 extra" '' 'bash' 'deploy ../../bad 1'; do
  if SSH_ORIGINAL_COMMAND="$command" bash /source/happymeal-ssh-dispatch 2>/dev/null; then exit 1; fi
done
[[ ! -f /sudo-call ]]
echo 'PASS: SSH dispatch accepts only the exact deployment grammar'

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
  case "$scenario" in
    missing)
      [[ $count == 4 ]]
      grep '^buildx build ' /publish-calls | grep -q 'happymeal-web:.* [^ ]*/Happymeal-FE$'
      grep '^buildx build ' /publish-calls |
        grep -q "ghcr.io/juampiii/happymeal-recognizer:sha-$sha --push [^ ]*/Happymeal-Recognizer$"
      refute grep -q -- '--target .*happymeal-recognizer:' /publish-calls
      [[ $(grep '^buildx build ' /publish-calls | grep -c ' [^ ]*/Happymeal-BE$') == 2 ]] ;;
    partial)
      [[ $count == 3 ]]
      grep '^buildx build ' /publish-calls | grep -q 'happymeal-recognizer:.* [^ ]*/Happymeal-Recognizer$'
      grep '^buildx build ' /publish-calls | grep -q 'happymeal-migrate:.* [^ ]*/Happymeal-BE$'
      grep '^buildx build ' /publish-calls | grep -q 'happymeal-web:.* [^ ]*/Happymeal-FE$' ;;
    existing) [[ $count == 0 ]] ;;
  esac
done
echo unavailable > /publish-scenario
: > /publish-calls
if bash /source/publish-images.sh "$sha" >/test-output 2>&1; then exit 1; fi
refute grep -q '^buildx build ' /publish-calls
echo 'PASS: publication preserves commit tags, retries partial uploads and fails closed on registry errors'
