#!/bin/bash
# Run ONLY inside a disposable container, from the repository root:
#
#   docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 \
#     --mount "type=bind,source=$PWD/Happymeal-BE/deploy/backup,target=/source,readonly" \
#     postgres:18-trixie /source/test-backup.sh
#
# It runs the real script against a temporary PostgreSQL inside that container. The
# docker command is a shim that runs "docker exec <container> ..." locally.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_BACKUP_TEST:-} == 1 ]] || exit 2

script=/usr/local/sbin/happymeal-backup
config=/etc/happymeal/backup/databases.conf
lock=/var/lib/happymeal-deploy/state/lock
scheduled=/var/backups/happymeal/scheduled
pg_bin=$(pg_config --bindir)

install -d /etc/happymeal/backup /usr/local/bin /usr/local/sbin
install -m 755 /source/happymeal-backup "$script"
install -d -o postgres -g postgres /tmp/pgdata
gosu postgres "$pg_bin/initdb" -D /tmp/pgdata -U happymeal --auth=trust >/dev/null
gosu postgres "$pg_bin/pg_ctl" -D /tmp/pgdata -l /tmp/pgdata/log -o "-c listen_addresses=''" -w start >/dev/null
for database in happymeal other; do
  createdb -U happymeal "$database"
  psql -q -U happymeal -d "$database" -v ON_ERROR_STOP=1 \
    -c "CREATE TABLE recipes (name text); INSERT INTO recipes VALUES ('soup of $database');"
done

# /scenario applies to the dumps of the container named in /scenario-container.
cat > /usr/local/bin/docker <<MOCK
#!/bin/bash
set -eu
export PATH=$pg_bin:\$PATH
MOCK
cat >> /usr/local/bin/docker <<'MOCK'
printf '%s\n' "$*" >> /calls
[[ $1 == exec ]]
shift
[[ $1 != -i ]] || shift
container=$1
shift
scenario=success
[[ $container != "$(cat /scenario-container)" ]] || scenario=$(cat /scenario)
if [[ $1 == pg_dump ]]; then
  if flock -n /var/lib/happymeal-deploy/state/lock true; then echo free >> /lock-seen; else echo held >> /lock-seen; fi
  case $scenario in
    fail) echo partial; exit 1 ;;
    empty) exit 0 ;;
    garbage) echo 'this is not a dump'; exit 0 ;;
    hang) echo partial; touch /hanging; exec sleep 30 ;;
    slow) echo start >> /events; sleep 1; "$@"; echo end >> /events; exit 0 ;;
  esac
fi
exec "$@"
MOCK
# Shortens the 10 minute wait and records what the script asked for.
cat > /usr/local/bin/flock <<'MOCK'
#!/bin/bash
if [[ $1 == -w ]]; then
  echo "$2" >> /lock-waits
  [[ ! -e /short-wait ]] || set -- -w 1 "${@:3}"
fi
exec /usr/bin/flock "$@"
MOCK
chmod 755 /usr/local/bin/{docker,flock}

reset_case() {
  rm -rf /var/lib/happymeal-deploy /var/backups/happymeal /short-wait /hanging /pwned
  : > /calls
  : > /events
  : > /lock-seen
  : > /lock-waits
  echo success > /scenario
  echo happymeal-postgres > /scenario-container
  install -m 600 /source/databases.conf "$config"
}
add_other() { echo 'other other-postgres happymeal other' >> "$config"; }
run_backup() { "$script" >/test-output 2>&1; }
expect_fail() {
  if run_backup; then echo 'Expected backup failure' >&2; cat /test-output >&2; exit 1; fi
}
# All files below the scheduled folder, temporary ones included.
files() { find "$scheduled" -type f 2>/dev/null | wc -l; }
dumps() { find "$scheduled/$1" -maxdepth 1 -type f -name '*.dump' 2>/dev/null | wc -l; }
restored_recipe() {
  local dump
  dump=$(find "$scheduled/$1" -maxdepth 1 -type f -name '*.dump' | sort | tail -n 1)
  dropdb -U happymeal --if-exists scratch
  createdb -U happymeal scratch
  pg_restore -U happymeal -d scratch --exit-on-error "$dump"
  psql -U happymeal -d scratch -tA -c 'SELECT name FROM recipes'
}

bash -n "$script"
reset_case
[[ $(grep -vc '^#' /source/databases.conf) == 1 ]]
grep -qx 'happymeal happymeal-postgres happymeal happymeal' /source/databases.conf
(umask 022; run_backup)
[[ $(files) == 1 && $(dumps happymeal) == 1 ]]
[[ $(basename "$scheduled"/happymeal/*.dump) =~ ^[0-9]{8}T[0-9]{15}\.dump$ ]]
[[ $(restored_recipe happymeal) == 'soup of happymeal' ]]
grep -qx 'exec happymeal-postgres pg_dump -U happymeal -d happymeal -Fc' /calls
grep -qx 'exec -i happymeal-postgres pg_restore --list' /calls
for directory in /var/backups/happymeal "$scheduled" "$scheduled/happymeal"; do
  [[ $(stat -c '%a %U %G' "$directory") == '700 root root' ]]
done
[[ $(stat -c '%a %U %G' "$scheduled"/happymeal/*.dump) == '600 root root' ]]
[[ $(cat /lock-seen) == held && $(cat /lock-waits) == 600 ]]
/usr/bin/flock -n "$lock" true
echo 'PASS: restorable root-only dump, taken under the deployment lock'

reset_case
printf '\n   # comment\n\tother \t other-postgres  happymeal other' >> "$config"
run_backup
run_backup
[[ $(dumps happymeal) == 2 && $(dumps other) == 2 && $(files) == 4 ]]
[[ $(restored_recipe other) == 'soup of other' ]]
echo 'PASS: a new line adds a database and each run adds one dump per database'

reset_case
install -d "$scheduled/happymeal" /var/lib/happymeal-deploy/state
echo partial > "$scheduled/happymeal/.pending-abandoned"
touch /var/lib/happymeal-deploy/state/needs-recovery
run_backup
[[ $(dumps happymeal) == 1 && $(files) == 1 ]]
[[ -f /var/lib/happymeal-deploy/state/needs-recovery ]]
echo 'PASS: backs up while recovery is pending and removes an abandoned temporary file'

for scenario in fail empty garbage; do
  reset_case
  add_other
  echo "$scenario" > /scenario
  expect_fail
  grep -q 'Backup of happymeal failed' /test-output
  [[ $(dumps happymeal) == 0 && $(dumps other) == 1 && $(files) == 1 ]]
  echo "PASS: $scenario dump leaves no file, the other database is dumped and the run fails"
done

reset_case
echo 'missing happymeal-postgres happymeal does_not_exist' >> "$config"
add_other
expect_fail
[[ $(dumps happymeal) == 1 && $(dumps missing) == 0 && $(dumps other) == 1 && $(files) == 2 ]]
echo 'PASS: a real pg_dump failure leaves no file and does not stop later databases'

for signal in TERM HUP; do
  reset_case
  add_other
  echo hang > /scenario
  # Signal the whole process group, as systemd does when it stops a service.
  setsid "$script" >/test-output 2>&1 &
  pid=$!
  for ((attempt=0; attempt<100; attempt++)); do [[ ! -e /hanging ]] || break; sleep 0.1; done
  [[ -e /hanging && $(files) == 1 ]]
  kill -"$signal" -- "-$pid"
  if wait "$pid"; then echo 'Expected interrupted run to fail' >&2; exit 1; fi
  [[ $(files) == 0 ]]
  /usr/bin/flock -n "$lock" true
  echo "PASS: a run interrupted by SIG$signal leaves no file and no lock"
done

reset_case
install -d /var/lib/happymeal-deploy/state
touch /short-wait
exec 8>"$lock"
/usr/bin/flock -n 8
expect_fail
exec 8>&-
grep -q 'Deployment lock not obtained' /test-output
[[ $(cat /lock-waits) == 600 && ! -s /calls && $(files) == 0 ]]
echo 'PASS: a lock that is not obtained within 10 minutes fails the run without dumping'

reset_case
echo slow > /scenario
"$script" >/test-output 2>&1 &
first=$!
"$script" >/test-output-second 2>&1 &
second=$!
wait "$first"
wait "$second"
[[ $(paste -sd ' ' /events) == 'start end start end' ]]
[[ $(dumps happymeal) == 2 && $(files) == 2 ]]
for dump in "$scheduled"/happymeal/*.dump; do pg_restore --file=/dev/null "$dump"; done
echo 'PASS: concurrent runs dump one after the other and keep both dumps complete'

invalid_lines=(
  '../escape happymeal-postgres happymeal happymeal'
  'a/b happymeal-postgres happymeal happymeal'
  '.. happymeal-postgres happymeal happymeal'
  '.hidden happymeal-postgres happymeal happymeal'
  'name --privileged happymeal happymeal'
  'name happymeal-postgres -x happymeal'
  'name happymeal-postgres happymeal host=elsewhere'
  'name happymeal-postgres happymeal $(touch${IFS}/pwned)'
  'name happymeal-postgres happymeal *'
  'name happymeal-postgres happymeal'
  'name happymeal-postgres happymeal happymeal extra'
  'happymeal other-postgres happymeal other'
  $'name happymeal-postgres happymeal happymeal\r'
  'touch /pwned'
)
for line in "${invalid_lines[@]}"; do
  reset_case
  printf '%s\n' "$line" >> "$config"
  expect_fail
  grep -q 'Invalid database list' /test-output
  [[ ! -s /calls && $(files) == 0 && ! -e /pwned && ! -e /var/backups/happymeal ]]
done
reset_case
echo '# nothing' > "$config"
expect_fail
rm "$config"
expect_fail
[[ ! -s /calls && ! -e /var/backups/happymeal ]]
echo 'PASS: invalid, empty or missing database lists fail without running anything'
