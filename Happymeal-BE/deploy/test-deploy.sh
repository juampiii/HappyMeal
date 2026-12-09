#!/bin/bash
# Run ONLY inside the disposable container described in README.md.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2
install -d /etc/happymeal /usr/local/bin /usr/local/sbin
touch /etc/happymeal/compose.testing.yml
# Characters that the deployment accepts in a password: one of each kind that is not a letter or a digit.
printf 'MENUPLANNING_DB_PASSWORD=%s\n' 'Test-pass_1/+=.~' > /etc/happymeal/runtime.env
# A real PostgreSQL answers the psql calls that the deployment makes, so that the creation of the menu
# database and its user is tested, and tested twice, against the real SQL. Superuser happymeal, as on the server.
install -d -o postgres -g postgres /tmp/pgdata /tmp/pgsock
su postgres -s /bin/sh -c "initdb -D /tmp/pgdata -U happymeal --auth=trust >/dev/null \
  && pg_ctl -D /tmp/pgdata -w -l /tmp/pg.log -o \"-c listen_addresses='' -k /tmp/pgsock\" start >/dev/null"
pg() { psql -h /tmp/pgsock -U happymeal -d "${database:-happymeal}" -v ON_ERROR_STOP=1 -tA "$@"; }
createdb -h /tmp/pgsock -U happymeal happymeal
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
  # The menu service is only handled once the API is recorded as current and recovery is cleared.
  *' pull menuplanning menuplanning-migrate')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != menuplanning-pull-hangs ]] || exec /bin/sleep 30
    [[ $scenario != menuplanning-image-missing ]] ;;
  *' run --rm --no-deps menuplanning-migrate')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != menuplanning-migration-fail ]] ;;
  *' up -d --no-deps --pull never menuplanning')
    [[ -f /var/lib/happymeal-deploy/state/current && ! -e /var/lib/happymeal-deploy/state/needs-recovery ]]
    [[ $scenario != menuplanning-up-fail ]] ;;
  # The SQL arrives on standard input, never as an argument; it is kept to check that.
  *' exec -T postgres psql '*)
    [[ $scenario != menuplanning-db-fail ]] || { cat >/dev/null; exit 1; }
    while [[ $1 != psql ]]; do shift; done
    shift
    tee -a /sql-input | psql -h /tmp/pgsock "$@" ;;
  *' exec -T postgres pg_dump '*) [[ $scenario != backup-fail ]]; echo dump ;;
  *' exec -T postgres pg_restore --list') cat >/dev/null ;;
  *' run --rm --no-deps migrate') [[ $scenario != migration-fail ]] ;;
esac
MOCK
cat > /usr/local/bin/curl <<'MOCK'
#!/bin/sh
# The API answers on 8091 and the menu service on 8093.
case "$*" in
  *:8093/*) [ "$(cat /scenario)" != menuplanning-unhealthy ] ;;
  *) [ "$(cat /scenario)" != health-fail ] ;;
esac
MOCK
printf '#!/bin/sh\nexit 0\n' > /usr/local/bin/sleep
# Only the recognizer, RabbitMQ and menu service pulls are time-limited. Check the requested limit and shorten it.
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
  : > /sql-input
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

menuplanning_pull=$(grep -n ' pull menuplanning menuplanning-migrate$' /calls | cut -d: -f1)
menuplanning_sql=$(grep -n ' exec -T postgres psql -U happymeal -d happymeal ' /calls | cut -d: -f1)
menuplanning_migrate=$(grep -n ' run --rm --no-deps menuplanning-migrate$' /calls | cut -d: -f1)
menuplanning_up=$(grep -n ' up -d --no-deps --pull never menuplanning$' /calls | cut -d: -f1)
[[ -n $menuplanning_pull && -n $menuplanning_sql && -n $menuplanning_migrate && -n $menuplanning_up ]]
(( api_up < menuplanning_pull && rabbitmq_health < menuplanning_pull && menuplanning_pull < menuplanning_sql &&
   menuplanning_sql < menuplanning_migrate && menuplanning_migrate < menuplanning_up ))
# The password never appears in a command line or in the output of the deployment.
refute grep -q 'Test-pass' /calls /test-output
grep -q 'Test-pass_1/+=.~' /sql-input
echo 'PASS: menuplanning is pulled, its database prepared, migrated, started and checked after the API is verified'

[[ $(wc -l < /timeout-calls) == 3 ]]
grep -q '^--kill-after=10s 180s docker compose .* pull recognizer$' /timeout-calls
grep -q '^--kill-after=10s 180s docker compose .* pull rabbitmq$' /timeout-calls
grep -q '^--kill-after=10s 180s docker compose .* pull menuplanning menuplanning-migrate$' /timeout-calls
echo 'PASS: only the recognizer, RabbitMQ and menuplanning pulls have a time limit'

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
  grep -q ' up -d --no-deps --pull never menuplanning$' /calls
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
  grep -q ' up -d --no-deps --pull never menuplanning$' /calls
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
  grep -q ' up -d --no-deps --pull never menuplanning$' /calls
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

for scenario in menuplanning-image-missing menuplanning-pull-hangs menuplanning-db-fail menuplanning-migration-fail \
  menuplanning-up-fail menuplanning-unhealthy; do
  case $scenario in
    menuplanning-image-missing|menuplanning-pull-hangs) message='menuplanning image could not be pulled' ;;
    menuplanning-db-fail) message='menuplanning database could not be created' ;;
    menuplanning-migration-fail) message='menuplanning migration failed' ;;
    menuplanning-up-fail) message='menuplanning failed to start' ;;
    menuplanning-unhealthy) message='menuplanning did not become healthy' ;;
  esac
  reset_case "$scenario"
  expect_fail "$sha" 1
  grep -q "API deployed and healthy; $message for $sha; rerun the same commit to retry" /test-output
  refute grep -q 'Deployment healthy' /test-output
  # API, web, recognizer and RabbitMQ are fully deployed regardless of the menu service.
  grep -q ' up -d --no-deps --pull never api$' /calls
  grep -q ' up -d --no-deps --pull never web$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} web-container$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} recognizer-container$' /calls
  grep -q 'inspect -f {{.State.Health.Status}} rabbitmq-container$' /calls
  case $scenario in
    menuplanning-image-missing|menuplanning-pull-hangs)
      refute grep -q ' exec -T postgres psql ' /calls
      refute grep -q ' run --rm --no-deps menuplanning-migrate$' /calls
      refute grep -q ' up -d --no-deps --pull never menuplanning$' /calls ;;
    menuplanning-db-fail)
      refute grep -q ' run --rm --no-deps menuplanning-migrate$' /calls
      refute grep -q ' up -d --no-deps --pull never menuplanning$' /calls ;;
    menuplanning-migration-fail)
      grep -q 'Migration of menuplanning failed; root can inspect /var/lib/happymeal-deploy/state/menuplanning-migration.log' /test-output
      refute grep -q ' up -d --no-deps --pull never menuplanning$' /calls ;;
  esac
  [[ -f /var/lib/happymeal-deploy/state/current ]]
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  refute grep -q '^start ' /calls
  echo success > /scenario
  /usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
  grep -q 'Deployment healthy' /test-output
  /usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
  [[ ! -f /var/lib/happymeal-deploy/state/needs-recovery ]]
  echo "PASS: $scenario keeps API, web, recognizer and RabbitMQ deployed, needs no recovery and allows retries and later runs"
done

# A password that is missing or has characters that need quoting is refused before any SQL is sent.
cp /etc/happymeal/runtime.env /tmp/runtime-good
for line in 'MENUPLANNING_DB_PASSWORD=' "MENUPLANNING_DB_PASSWORD=bad'pass" 'MENUPLANNING_DB_PASSWORD=bad pass' 'OTHER=1'; do
  reset_case success
  printf '%s\n' "$line" > /etc/happymeal/runtime.env
  expect_fail "$sha" 1
  grep -q "API deployed and healthy; menuplanning database could not be created for $sha" /test-output
  grep -q 'MENUPLANNING_DB_PASSWORD must be set in runtime.env' /test-output
  refute grep -q ' exec -T postgres psql ' /calls
  refute grep -q ' up -d --no-deps --pull never menuplanning$' /calls
  grep -q ' up -d --no-deps --pull never web$' /calls
  [[ -f /var/lib/happymeal-deploy/state/current ]]
done
cp /tmp/runtime-good /etc/happymeal/runtime.env
echo 'PASS: an unusable menuplanning password is refused without sending SQL and without stopping the rest'

# Creating the database and its user can be repeated, never touches what exists and keeps the password current.
pg -c 'DROP DATABASE IF EXISTS menuplanning' -c 'DROP ROLE IF EXISTS menuplanning'
reset_case success
/usr/local/sbin/happymeal-deploy "$sha" 1 >/test-output
[[ $(pg -c "SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = 'menuplanning'") == menuplanning ]]
[[ $(pg -c "SELECT rolcanlogin AND NOT rolsuper AND NOT rolcreatedb FROM pg_roles WHERE rolname = 'menuplanning'") == t ]]
[[ $(pg -c "SELECT rolpassword LIKE 'SCRAM-SHA-256\$%' FROM pg_authid WHERE rolname = 'menuplanning'") == t ]]
database_id=$(pg -c "SELECT oid FROM pg_database WHERE datname = 'menuplanning'")
database=menuplanning pg -c 'CREATE TABLE kept (id int)' -c 'INSERT INTO kept VALUES (1)'
password_before=$(pg -c "SELECT rolpassword FROM pg_authid WHERE rolname = 'menuplanning'")
printf 'MENUPLANNING_DB_PASSWORD="New-pass.2"\n' > /etc/happymeal/runtime.env
reset_case success
/usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
reset_case success
/usr/local/sbin/happymeal-deploy "$sha" 2 >/test-output
[[ $(pg -c "SELECT oid FROM pg_database WHERE datname = 'menuplanning'") == "$database_id" ]]
[[ $(pg -c "SELECT count(*) FROM pg_roles WHERE rolname = 'menuplanning'") == 1 ]]
[[ $(database=menuplanning pg -c 'SELECT id FROM kept') == 1 ]]
[[ $(pg -c "SELECT rolpassword FROM pg_authid WHERE rolname = 'menuplanning'") != "$password_before" ]]
grep -q 'New-pass.2' /sql-input
refute grep -q 'New-pass' /calls /test-output
cp /tmp/runtime-good /etc/happymeal/runtime.env
# The user exists but its database was removed: only the database is created.
pg -c 'DROP DATABASE menuplanning'
reset_case success
/usr/local/sbin/happymeal-deploy "$sha" 3 >/test-output
[[ $(pg -c "SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = 'menuplanning'") == menuplanning ]]
echo 'PASS: the menuplanning database and user are created when missing, repeated without changes and with the current password'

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
      [[ $count == 6 ]]
      grep '^buildx build ' /publish-calls | grep -q 'happymeal-web:.* [^ ]*/Happymeal-FE$'
      grep '^buildx build ' /publish-calls |
        grep -q "ghcr.io/juampiii/happymeal-recognizer:sha-$sha --push [^ ]*/Happymeal-Recognizer$"
      refute grep -q -- '--target .*happymeal-recognizer:' /publish-calls
      [[ $(grep '^buildx build ' /publish-calls | grep -c ' [^ ]*/Happymeal-BE$') == 4 ]]
      # The menu service images are two stages of its own Dockerfile.
      grep '^buildx build ' /publish-calls |
        grep -q -- "--file [^ ]*/MenuPlanning/Dockerfile --target final .*--tag ghcr.io/juampiii/happymeal-menuplanning:sha-$sha --push [^ ]*/Happymeal-BE$"
      grep '^buildx build ' /publish-calls |
        grep -q -- "--file [^ ]*/MenuPlanning/Dockerfile --target migrate .*--tag ghcr.io/juampiii/happymeal-menuplanning-migrate:sha-$sha --push [^ ]*/Happymeal-BE$"
      grep '^buildx build ' /publish-calls |
        grep -q -- "--file [^ ]*/RecipeBook/Dockerfile --target migrate .*--tag ghcr.io/juampiii/happymeal-migrate:sha-$sha " ;;
    partial)
      [[ $count == 5 ]]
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
