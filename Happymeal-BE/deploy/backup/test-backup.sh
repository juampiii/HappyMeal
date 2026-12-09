#!/bin/bash
# Run ONLY inside a disposable container, from the repository root:
#
#   docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 \
#     --mount "type=bind,source=$PWD/Happymeal-BE/deploy/backup,target=/source,readonly" \
#     postgres:18-trixie -c \
#     'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq rclone curl >/dev/null && bash /source/test-backup.sh'
#
# It runs the real script against a temporary PostgreSQL inside that container. The
# docker command is a shim that runs "docker exec <container> ..." locally. rclone is the
# Debian one; the Drive remote of the example configuration becomes a local folder. curl is a
# test double, except against local addresses: healthchecks.io is never contacted.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_BACKUP_TEST:-} == 1 ]] || exit 2

script=/usr/local/sbin/happymeal-backup
config=/etc/happymeal/backup/databases.conf
lock=/var/lib/happymeal-deploy/state/lock
scheduled=/var/backups/happymeal/scheduled
pg_bin=$(pg_config --bindir)
rclone_config=/etc/happymeal/backup/rclone.conf
destination=/tmp/drive/happymeal-backups
ping_url_file=/etc/happymeal/backup/ping-url
# A reserved domain that never resolves; the last part plays the secret of the real address.
ping_url=https://ping.invalid/test-only-ping-secret
echo test-only-ping-secret > /secret-pattern
password=$(/usr/bin/rclone obscure test-only-password)
salt=$(/usr/bin/rclone obscure test-only-salt)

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
# /unready-checks is how many more checks the container of /unready-container rejects;
# until then its dumps fail too.
if [[ $container == "$(cat /unready-container)" ]]; then
  left=$(cat /unready-checks)
  if [[ $1 == pg_isready ]]; then
    if flock -n /var/lib/happymeal-deploy/state/lock true 2>/dev/null || [[ ! -e /var/lib/happymeal-deploy/state/lock ]]; then
      echo free >> /ready-seen
    else
      echo held >> /ready-seen
    fi
    if (( left > 0 )); then echo $((left - 1)) > /unready-checks; exit 1; fi
  elif [[ $1 == pg_dump ]] && (( left > 0 )); then
    exit 1
  fi
fi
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
# /now fixes the timestamp of the new dumps and /date-fails breaks it.
cat > /usr/local/bin/date <<'MOCK'
#!/bin/bash
if [[ $* == '-u +%Y%m%dT%H%M%S%N' ]]; then
  [[ ! -e /date-fails ]] || exit 1
  [[ ! -e /now ]] || exec cat /now
fi
exec /usr/bin/date "$@"
MOCK
# Records and skips the pauses between readiness checks.
cat > /usr/local/bin/sleep <<'MOCK'
#!/bin/bash
[[ $* != 5 ]] || { echo "$1" >> /pauses; exit 0; }
exec /usr/bin/sleep "$@"
MOCK
# Records whether the lock is free when a dump is removed. /rm-fails breaks the removal of
# the dumps of the happymeal database.
cat > /usr/local/bin/rm <<'MOCK'
#!/bin/bash
target=${!#}
if [[ $target == /var/backups/happymeal/*.dump ]]; then
  if /usr/bin/flock -n /var/lib/happymeal-deploy/state/lock true; then echo free >> /retention-seen; else echo held >> /retention-seen; fi
  [[ ! -e /rm-fails || $target != */scheduled/happymeal/* ]] || exit 1
fi
exec /bin/rm "$@"
MOCK
# Records whether the deployment lock is free during each rclone call. /copy-fails names a
# database whose upload fails, /slow-upload records overlapping uploads, /later-dump adds a
# newer local dump before the upload, as an overlapping run would, and
# /duplicate-listing lists every remote file twice, as Google Drive may.
cat > /usr/local/bin/rclone <<'MOCK'
#!/bin/bash
set -euo pipefail
command=$4
if /usr/bin/flock -n /var/lib/happymeal-deploy/state/lock true 2>/dev/null; then
  echo free >> /upload-lock-seen
else
  echo held >> /upload-lock-seen
fi
if [[ $command == copy ]]; then
  [[ ${!#} != "happymeal-crypt:$(cat /copy-fails)" ]] || exit 1
  if [[ -e /slow-upload ]]; then
    echo start >> /upload-events
    sleep 1
    /usr/bin/rclone "$@"
    echo end >> /upload-events
    exit 0
  fi
fi
if [[ $command == config && -e /later-dump ]]; then
  directory=/var/backups/happymeal/scheduled/happymeal
  cp "$directory"/*.dump "$directory/20260318T233000000000000.dump"
fi
if [[ $command == copy && -e /hang-upload ]]; then
  touch /hanging
  exec sleep 30
fi
if [[ $command == lsf && -e /duplicate-listing ]]; then
  /usr/bin/rclone "$@" | sed p
  exit 0
fi
exec /usr/bin/rclone "$@"
MOCK
# Records every notice instead of sending it: its kind, its arguments, the configuration read
# from standard input, whether both locks are free and whether any process shows the secret in
# its arguments or environment. /curl-exit is the result it gives. /real-curl hands the call
# to the real curl, for the cases that use a local address.
cat > /usr/local/bin/curl <<'MOCK'
#!/bin/bash
set -euo pipefail
settings=$(cat)
printf '%s\n' "$*" >> /curl-args
printf '%s\n' "$settings" >> /curl-config
for file in /var/lib/happymeal-deploy/state/{lock,backup-upload.lock}; do
  if [[ ! -e $file ]] || /usr/bin/flock -n "$file" true; then
    echo free >> /notice-lock-seen
  else
    echo held >> /notice-lock-seen
  fi
done
# grep reads the files itself: some cannot be read, which would fail a pipeline from cat.
if grep -aqsFf /secret-pattern /proc/[0-9]*/cmdline /proc/[0-9]*/environ; then
  echo leaked >> /leaks
fi
if [[ $settings == */fail\" ]]; then echo failure >> /notices; else echo success >> /notices; fi
if [[ -e /real-curl ]]; then
  [[ $settings == 'url = "https://127.0.0.1:'* ]] || exit 99
  exec /usr/bin/curl "$@" <<< "$settings"
fi
exit "$(cat /curl-exit)"
MOCK
chmod 755 /usr/local/bin/{docker,flock,date,rm,sleep,rclone,curl}

# The example configuration with a local folder instead of Drive: its secrets stay unedited.
write_example_config() {
  sed -e 's|^type = drive$|type = alias\nremote = /tmp/drive|' \
    /source/rclone.conf.example > "$rclone_config"
  chmod 600 "$rclone_config"
}
# The same with test secrets.
write_rclone_config() {
  write_example_config
  sed -i -e "s|^password = .*|password = $password|" \
    -e "s|^password2 = .*|password2 = $salt|" "$rclone_config"
}

reset_case() {
  rm -rf /var/lib/happymeal-deploy /var/backups/happymeal /short-wait /hanging /pwned \
    /now /date-fails /rm-fails /slow-upload /duplicate-listing /tmp/drive /tmp/restored \
    /hang-upload /real-curl /later-dump
  echo "$ping_url" > "$ping_url_file"
  chmod 600 "$ping_url_file"
  : > /notices
  : > /curl-args
  : > /curl-config
  : > /notice-lock-seen
  : > /leaks
  echo 0 > /curl-exit
  : > /upload-lock-seen
  : > /upload-events
  echo none > /copy-fails
  write_rclone_config
  : > /retention-seen
  : > /calls
  : > /events
  : > /lock-seen
  : > /lock-waits
  : > /pauses
  : > /ready-seen
  echo none > /unready-container
  echo 0 > /unready-checks
  echo success > /scenario
  echo happymeal-postgres > /scenario-container
  # One database, whatever the shipped list holds: the cases below count its files.
  printf 'happymeal happymeal-postgres happymeal happymeal
' > "$config"
  chmod 600 "$config"
}
add_other() { echo 'other other-postgres happymeal other' >> "$config"; }
# secret_unseen <output file>...: the ping address was not printed or shown by a process.
secret_unseen() {
  if grep -qFf /secret-pattern "$@" /curl-args; then
    echo 'The ping address was printed or passed as an argument' >&2; exit 1
  fi
  [[ ! -s /leaks ]] || { echo 'A process showed the ping address' >&2; exit 1; }
}
# notified <kind>...: exactly these notices, in order, each one with both locks free.
notified() {
  diff <(printf '%s\n' "$@") /notices
  [[ $(sort -u /notice-lock-seen) == free ]]
}
run_backup() {
  local result=0
  "$script" >/test-output 2>&1 || result=$?
  secret_unseen /test-output
  return "$result"
}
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

# seed <database> <stamp>...: older dumps; a stamp is YYYYMMDD or YYYYMMDDTHH.
seed() {
  local database=$1 stamp
  shift
  install -d "$scheduled/$database"
  for stamp in "$@"; do
    [[ $stamp == *T* ]] || stamp+=T03
    : > "$scheduled/$database/${stamp}3000000000000.dump"
  done
}
# kept <database> <stamp>...: exactly these dumps and no other file remain, newest last.
kept() {
  local database=$1 stamp expected=''
  shift
  for stamp in "$@"; do
    [[ $stamp == *T* ]] || stamp+=T03
    expected+="${stamp}3000000000000.dump"$'\n'
  done
  diff <(printf '%s' "$expected") <(find "$scheduled/$database" -maxdepth 1 -type f -printf '%f\n' | sort)
}

bash -n "$script"
reset_case
[[ $(grep -vc '^#' /source/databases.conf) == 2 ]]
grep -qx 'happymeal happymeal-postgres happymeal happymeal' /source/databases.conf
grep -qx 'menuplanning happymeal-postgres menuplanning menuplanning' /source/databases.conf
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
# The deployment lock first and then the upload lock.
[[ $(cat /lock-seen) == held && $(paste -sd ' ' /lock-waits) == '600 600' ]]
grep -qx 'exec happymeal-postgres pg_isready -U happymeal -d happymeal' /calls
[[ ! -s /pauses ]]
/usr/bin/flock -n "$lock" true
notified success
[[ $(cat /curl-config) == "url = \"$ping_url\"" ]]
[[ $(cat /curl-args) == '-q --config - --silent --fail --max-time 10 --retry 2 --retry-max-time 30' ]]
echo 'PASS: restorable root-only dump, taken under the deployment lock, then a success notice'

reset_case
printf '\n   # comment\n\tother \t other-postgres  happymeal other' >> "$config"
echo 20260101T033000000000000 > /now
run_backup
echo 20260102T033000000000000 > /now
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
  notified failure
  [[ $(cat /curl-config) == "url = \"$ping_url/fail\"" ]]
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
  notified failure
  secret_unseen /test-output
  echo "PASS: a run interrupted by SIG$signal leaves no file and no lock and notifies the failure"
done

reset_case
touch /hang-upload
setsid "$script" >/test-output 2>&1 &
pid=$!
for ((attempt=0; attempt<100; attempt++)); do [[ ! -e /hanging ]] || break; sleep 0.1; done
[[ -e /hanging ]]
kill -TERM -- "-$pid"
if wait "$pid"; then echo 'Expected interrupted run to fail' >&2; exit 1; fi
[[ $(dumps happymeal) == 1 ]]
notified failure
secret_unseen /test-output
echo 'PASS: a run interrupted during the upload releases the lock and notifies the failure'

reset_case
echo happymeal-postgres > /unready-container
echo 3 > /unready-checks
run_backup
[[ $(dumps happymeal) == 1 && $(restored_recipe happymeal) == 'soup of happymeal' ]]
[[ $(wc -l < /pauses) == 3 && $(sort -u /ready-seen) == free ]]
echo 'PASS: a database that becomes ready late is waited for, with the lock free'

# It never becomes ready and is listed first: the wait is bounded and shared by the list.
reset_case
add_other
echo 'late third-postgres happymeal other' >> "$config"
echo happymeal-postgres > /unready-container
echo 1000 > /unready-checks
expect_fail
grep -q 'Database happymeal is not ready' /test-output
grep -q 'Backup of happymeal failed' /test-output
[[ $(dumps happymeal) == 0 && $(dumps other) == 1 && $(dumps late) == 1 && $(files) == 2 ]]
[[ $(wc -l < /pauses) == 60 && $(sort -u /ready-seen) == free ]]
echo 'PASS: a database that never becomes ready fails after a bounded wait, the others are dumped'

reset_case
install -d /var/lib/happymeal-deploy/state
touch /short-wait
exec 8>"$lock"
/usr/bin/flock -n 8
expect_fail
exec 8>&-
grep -q 'Deployment lock not obtained' /test-output
[[ $(cat /lock-waits) == 600 && $(files) == 0 ]]
if grep -q 'pg_dump' /calls; then exit 1; fi
# The test itself holds the deployment lock when the notice is sent.
[[ $(cat /notices) == failure ]]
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
grep -q 'Backup of happymeal:' /test-output
grep -q 'Backup of happymeal:' /test-output-second
# Both dumps are of the same day (unless midnight passed), so retention keeps the newest.
(( $(dumps happymeal) >= 1 && $(files) == $(dumps happymeal) ))
for dump in "$scheduled"/happymeal/*.dump; do pg_restore --file=/dev/null "$dump"; done
echo 'PASS: concurrent runs dump one after the other and leave complete dumps'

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
  notified failure
done
reset_case
echo '# nothing' > "$config"
expect_fail
rm "$config"
expect_fail
[[ ! -s /calls && ! -e /var/backups/happymeal ]]
notified failure failure
echo 'PASS: invalid, empty or missing database lists fail without running anything'

# One backup per day across a year boundary. 2027-01-06 is a Wednesday and 2026 has 53
# ISO weeks: the week of 2026-12-28 already holds one of the 7 days, so it adds no copy.
reset_case
daily=()
for ((offset=66; offset>0; offset--)); do
  daily+=("$(/usr/bin/date -u -d "2027-01-06 $offset days ago" +%Y%m%d)")
done
[[ ${daily[0]} == 20261101 && ${daily[65]} == 20270105 ]]
seed happymeal "${daily[@]}"
echo 20270106T033000000000000 > /now
run_backup
kept happymeal 20261206 20261213 20261220 20261227 \
  20261231 20270101 20270102 20270103 20270104 20270105 20270106
[[ $(grep -c '^Removed old backup of happymeal: ' /test-output) == 56 ]]
[[ $(wc -l < /retention-seen) == 56 && $(sort -u /retention-seen) == free ]]
echo 'PASS: daily backups keep 11 files across a year boundary, removed with the lock free'

# Gaps and several backups per day. The 7th day is Thursday 2026-02-12: nothing else of its
# week is kept. Weeks end on Sunday: 02-08 and 02-02 share one, 02-01 is the one before.
reset_case
seed happymeal 20241230 20251006 20251103 20251105 20260112T08 20260112T20 20260201 \
  20260202 20260208 20260209 20260210 20260212T01 20260212T22 20260216 20260220 \
  20260302 20260310 20260317T01 20260317T23 20260318T01
echo 20260318T033000000000000 > /now
run_backup
kept happymeal 20251105 20260112T20 20260201 20260208 \
  20260212T22 20260216 20260220 20260302 20260310 20260317T23 20260318
[[ $(sort -u /retention-seen) == free ]]
echo 'PASS: gaps, several backups per day and the week that overlaps the 7 days'

# Anything that is not a dump of the script stays, whatever its date, as does everything
# outside the folders of the listed databases.
reset_case
seed happymeal 20200101T01 20200101T02
others=(
  "$scheduled/happymeal/manual.dump"
  "$scheduled/happymeal/20200101T000000000000000-abc.dump"
  "$scheduled/happymeal/20200101T000000000.dump"
  "$scheduled/happymeal/x20200101T000000000000000.dump"
  "$scheduled/happymeal/20200101T000000000000000.dump.bak"
  "$scheduled/happymeal/sub/20200101T000000000000000.dump"
  "$scheduled/happymeal/sub/20200101T000000000000001.dump"
  "$scheduled/unlisted/20200101T000000000000000.dump"
  "$scheduled/unlisted/20200101T000000000000001.dump"
  "$scheduled/20200101T000000000000000.dump"
  "$scheduled/20200101T000000000000001.dump"
  /var/backups/happymeal/20200101T000000000000000.dump
  /var/backups/happymeal/20200101T000000000000001.dump
)
for file in "${others[@]}"; do
  install -d "$(dirname "$file")"
  : > "$file"
done
echo 20260318T033000000000000 > /now
run_backup
for file in "${others[@]}"; do [[ -f $file ]]; done
[[ ! -e $scheduled/happymeal/20200101T013000000000000.dump ]]
[[ -f $scheduled/happymeal/20200101T023000000000000.dump ]]
[[ $(grep -c '^Removed old backup' /test-output) == 1 ]]
echo 'PASS: only own dumps of the listed databases are removed'

# Backups stopped long ago: age alone removes nothing, while repeated days are still reduced.
reset_case
echo fail > /scenario
seed happymeal 20200101 20200102T01 20200102T02 20200103
expect_fail
kept happymeal 20200101 20200102T02 20200103
[[ $(cat /retention-seen) == free ]]
echo 'PASS: retention runs after a failed dump and never removes backups for being old'

reset_case
add_other
seed happymeal 20200101T01 20200101T02
seed other 20200101T01 20200101T02
touch /rm-fails
echo 20260318T033000000000000 > /now
expect_fail
grep -q 'Retention of happymeal failed' /test-output
kept happymeal 20200101T01 20200101T02 20260318
kept other 20200101T02 20260318
notified failure
echo 'PASS: a failed removal fails the run and does not stop other databases'

# A name with the format but an impossible date: nothing of that folder is removed.
reset_case
add_other
seed happymeal 20200101T01 20200101T02 20201399
seed other 20200101T01 20200101T02
echo 20260318T033000000000000 > /now
expect_fail
grep -q 'Retention of happymeal failed' /test-output
kept happymeal 20200101T01 20200101T02 20201399 20260318
kept other 20200101T02 20260318
notified failure
echo 'PASS: a selection that fails removes nothing and does not stop other databases'

# A later dated dump of the same day, as a wrong clock leaves: retention removes the new one.
reset_case
add_other
seed happymeal 20260318T23
echo 20260318T033000000000000 > /now
expect_fail
grep -q 'Retention removes the new backup of happymeal' /test-output
grep -q 'Backup of happymeal failed' /test-output
kept happymeal 20260318T23
kept other 20260318
notified failure
echo 'PASS: a new backup that retention removes fails the run and notifies the failure'

reset_case
add_other
touch /date-fails
expect_fail
grep -q 'Backup of happymeal failed' /test-output
grep -q 'Backup of other failed' /test-output
[[ $(files) == 0 ]]
echo 'PASS: a failing date leaves no file and fails the run'

# remote <rclone arguments>: the test's own view of the destination.
remote() { /usr/bin/rclone --config "$rclone_config" "$@"; }
# Files stored at the destination, as they are there.
stored() { find /tmp/drive -type f 2>/dev/null | wc -l; }
# seed_remote <database> <file name>...: copies already at the destination.
seed_remote() {
  local database=$1 file
  shift
  rm -rf /tmp/seed
  install -d /tmp/seed
  for file in "$@"; do
    install -d "$(dirname "/tmp/seed/$file")"
    echo "$file" > "/tmp/seed/$file"
  done
  remote copy /tmp/seed "happymeal-crypt:$database"
}
dump_names() {
  local stamp
  for stamp in "$@"; do
    [[ $stamp == *T* ]] || stamp+=T03
    printf '%s3000000000000.dump\n' "$stamp"
  done
}
# remote_kept <database> <stamp>...: exactly these copies are directly in the remote folder.
remote_kept() {
  local database=$1
  shift
  diff <(dump_names "$@") <(remote lsf --files-only "happymeal-crypt:$database" | sort)
}
# matches <database>: the destination decrypts to exactly the local files.
matches() {
  rm -rf /tmp/restored
  remote copy "happymeal-crypt:$1" /tmp/restored
  diff -r "$scheduled/$1" /tmp/restored
}

reset_case
add_other
RCLONE_CRYPT_NO_DATA_ENCRYPTION=true RCLONE_CONFIG_HAPPYMEAL_CRYPT_TYPE=alias run_backup
[[ $(stored) == 2 && $(find "$destination" -type f | wc -l) == 2 ]]
if grep -rqE 'PGDMP|soup|recipes' /tmp/drive; then exit 1; fi
if find "$destination" -mindepth 1 -printf '%P\n' | grep -qE 'happymeal|other|dump|20[0-9]{6}'; then exit 1; fi
while IFS= read -r file; do [[ $(head -c 6 "$file") == RCLONE ]]; done < <(find /tmp/drive -type f)
matches happymeal
matches other
[[ $(sort -u /upload-lock-seen) == free ]]
echo 'PASS: contents and names are encrypted, decrypt to the originals and upload without the lock'

reset_case
seed happymeal 20260101
: > "$scheduled/happymeal/manual.dump"
echo 20260102T033000000000000 > /now
run_backup
remote_kept happymeal 20260101 20260102
echo 'PASS: only own dumps are uploaded, including older ones that the destination lacks'

reset_case
: > /tmp/drive
echo 20260101T033000000000000 > /now
expect_fail
grep -q 'Upload of happymeal failed' /test-output
[[ $(dumps happymeal) == 1 && $(restored_recipe happymeal) == 'soup of happymeal' ]]
/bin/rm /tmp/drive
echo 20260102T033000000000000 > /now
run_backup
remote_kept happymeal 20260101 20260102
matches happymeal
echo 'PASS: an unavailable destination keeps the local backup, fails, and the next run uploads it'

reset_case
add_other
seed_remote happymeal $(dump_names 20200101T01 20200101T02)
seed_remote other $(dump_names 20200101T01 20200101T02)
echo happymeal > /copy-fails
echo 20260318T033000000000000 > /now
expect_fail
grep -q 'Upload of happymeal failed' /test-output
[[ $(dumps happymeal) == 1 && $(dumps other) == 1 ]]
remote_kept happymeal 20200101T01 20200101T02
remote_kept other 20200101T02 20260318
notified failure
echo 'PASS: a failed upload removes nothing remotely and does not stop the other database'

reset_case
echo 20260101T033000000000000 > /now
run_backup
seed_remote happymeal $(dump_names 20200101T01 20200101T02)
# Changes one stored byte of the uploaded copy, keeping its size.
copy=$(find /tmp/drive -type f -size +200c)
[[ -f $copy ]]
byte=$(tail -c 1 "$copy" | od -An -tu1)
printf "\\$(printf '%03o' $(((byte + 1) % 256)))" |
  dd of="$copy" bs=1 seek=$(($(stat -c %s "$copy") - 1)) conv=notrunc status=none
corrupted=$(sha256sum "$copy")
echo 20260102T033000000000000 > /now
expect_fail
grep -q 'Upload of happymeal failed' /test-output
remote_kept happymeal 20200101T01 20200101T02 20260101 20260102
[[ $(sha256sum "$copy") == "$corrupted" && $(dumps happymeal) == 2 ]]
notified success failure
echo 'PASS: a copy that differs fails the run, is not overwritten and blocks remote retention'

# A reinstalled server: no local backups, then a first one.
reset_case
seed_remote happymeal $(dump_names 20260101 20260102 20260103)
before=$(find /tmp/drive -type f -printf '%P %s %T@\n' | sort)
echo fail > /scenario
expect_fail
[[ $(files) == 0 && $(find /tmp/drive -type f -printf '%P %s %T@\n' | sort) == "$before" ]]
/bin/rm -rf "$scheduled"
echo success > /scenario
echo 20260104T033000000000000 > /now
run_backup
remote_kept happymeal 20260101 20260102 20260103 20260104
echo 'PASS: an empty or reinstalled server folder deletes nothing at the destination'

reset_case
daily=()
for ((offset=66; offset>0; offset--)); do
  daily+=("$(/usr/bin/date -u -d "2027-01-06 $offset days ago" +%Y%m%d)")
done
others=(manual.dump 20200101T000000000.dump 20200101T000000000000000.dump.bak
  sub/20200101T000000000000000.dump sub/20200101T000000000000001.dump)
seed_remote happymeal $(dump_names "${daily[@]}") "${others[@]}"
seed_remote unlisted $(dump_names 20200101T01 20200101T02)
echo 20270106T033000000000000 > /now
run_backup
diff <({ dump_names 20261206 20261213 20261220 20261227 20261231 20270101 20270102 20270103 \
    20270104 20270105 20270106; printf '%s\n' "${others[@]}"; } | sort) \
  <(remote lsf -R --files-only happymeal-crypt:happymeal | sort)
remote_kept unlisted 20200101T01 20200101T02
[[ $(grep -c '^Removed old copy of happymeal: ' /test-output) == 56 ]]
[[ $(sort -u /upload-lock-seen) == free ]]
echo 'PASS: remote retention keeps exactly the expected copies and ignores other files'

reset_case
seed_remote happymeal $(dump_names 20200101T01 20200101T02 20200102)
touch /duplicate-listing
echo 20260318T033000000000000 > /now
run_backup
remote_kept happymeal 20200101T02 20200102 20260318
[[ $(grep -c '^Removed old copy' /test-output) == 1 ]]
echo 'PASS: a name listed twice never removes a kept copy'

# A later dated copy that only the destination has: its retention would remove the new one.
reset_case
add_other
seed_remote happymeal $(dump_names 20200101T01 20200101T02 20260318T23)
seed_remote other $(dump_names 20200101T01 20200101T02)
echo 20260318T033000000000000 > /now
expect_fail
grep -q 'Retention in Drive would remove the new copy of happymeal' /test-output
grep -q 'Upload of happymeal failed' /test-output
kept happymeal 20260318
remote_kept happymeal 20200101T01 20200101T02 20260318 20260318T23
remote_kept other 20200101T02 20260318
notified failure
echo 'PASS: a new copy that remote retention would remove fails the run and removes nothing there'

reset_case
touch /later-dump
echo 20260318T033000000000000 > /now
run_backup
kept happymeal 20260318 20260318T23
remote_kept happymeal 20260318T23
notified success
echo 'PASS: a newer dump of an overlapping run replaces the copy without failing the run'

# refused_destination <message>: the local backup is made and nothing reaches the destination.
refused_destination() {
  expect_fail
  grep -q "$1" /test-output
  grep -q 'Upload to Drive skipped' /test-output
  [[ $(dumps happymeal) == 1 && $(stored) == 0 ]]
  if grep -qF -e "$password" -e "$salt" /test-output; then exit 1; fi
  # The last notice: some cases call this twice.
  [[ $(tail -n 1 /notices) == failure ]]
}
reset_case
printf '[happymeal-crypt]\ntype = alias\nremote = /tmp/drive\n' > "$rclone_config"
refused_destination 'is not of type crypt'
reset_case
sed -i 's/^type = crypt$/type = crypt\nno_data_encryption = true/' "$rclone_config"
refused_destination 'does not encrypt file contents'
reset_case
sed -i 's/^\[happymeal-crypt\]$/[renamed]/' "$rclone_config"
refused_destination 'Remote happymeal-crypt cannot be read'
reset_case
/bin/rm "$rclone_config"
refused_destination 'rclone configuration not found'
for setting in 'filename_encryption = off' 'filename_encryption = obfuscate' \
  'directory_name_encryption = false'; do
  reset_case
  sed -i "s/^type = crypt$/type = crypt\n$setting/" "$rclone_config"
  refused_destination 'does not encrypt file and folder names'
done
echo 'PASS: a remote that does not encrypt, is missing or has no configuration uploads nothing'

reset_case
sed -i 's/^type = crypt$/type = crypt\nfilename_encryption = standard\ndirectory_name_encryption = true/' \
  "$rclone_config"
run_backup
[[ $(stored) == 1 ]]
echo 'PASS: the default name encryption written explicitly is accepted'

# rclone itself cannot use the unedited example.
reset_case
write_example_config
install -d /tmp/seed-example
echo test > /tmp/seed-example/file
if /usr/bin/rclone --config "$rclone_config" copy /tmp/seed-example happymeal-crypt:x \
  >/test-output 2>&1; then exit 1; fi
grep -q 'failed to decrypt password' /test-output
[[ $(stored) == 0 ]]
refused_destination 'still holds a password placeholder'
for key in password password2; do
  # One placeholder left, new or old.
  for placeholder in '<OBSCURED_SALT>' REPLACE_WITH_OBSCURED_SALT; do
    reset_case
    sed -i "s|^$key = .*|$key = $placeholder|" "$rclone_config"
    refused_destination 'still holds a password placeholder'
  done
  reset_case
  sed -i "/^$key = /d" "$rclone_config"
  refused_destination "has no $key\$"
  reset_case
  sed -i "s|^$key = .*|$key =|" "$rclone_config"
  refused_destination "has no $key\$"
done
echo 'PASS: placeholder, missing or empty password and salt upload nothing'

reset_case
mv /usr/local/bin/rclone /tmp/rclone-shim
mv /usr/bin/rclone /tmp/rclone-real
refused_destination 'rclone is not installed'
mv /tmp/rclone-shim /usr/local/bin/rclone
mv /tmp/rclone-real /usr/bin/rclone
echo 'PASS: without rclone the local backup is made and the run fails'

reset_case
touch /slow-upload
"$script" >/test-output 2>&1 &
first=$!
"$script" >/test-output-second 2>&1 &
second=$!
wait "$first"
wait "$second"
[[ $(paste -sd ' ' /upload-events) == 'start end start end' ]]
[[ $(stored) == "$(dumps happymeal)" ]]
matches happymeal
echo 'PASS: concurrent runs upload one after the other without duplicates'

reset_case
install -d /var/lib/happymeal-deploy/state
touch /short-wait
exec 7>/var/lib/happymeal-deploy/state/backup-upload.lock
/usr/bin/flock -n 7
expect_fail
exec 7>&-
grep -q 'Upload lock not obtained' /test-output
[[ $(dumps happymeal) == 1 && $(stored) == 0 ]]
# The test itself holds the upload lock when the notice is sent.
[[ $(cat /notices) == failure ]]
echo 'PASS: while another run uploads, the local backup is made and nothing is uploaded'

# Failures of a step that the script does not handle itself end it through errexit.
reset_case
install -d /var/backups
: > /var/backups/happymeal
expect_fail
notified failure
/bin/rm /var/backups/happymeal
echo 'PASS: a step that aborts the script notifies the failure'

# refused_ping_url <message>: backup and upload work, no notice is sent and the run fails.
refused_ping_url() {
  expect_fail
  grep -q "$1" /test-output
  grep -q 'this run will end as failed' /test-output
  [[ $(dumps happymeal) == 1 && $(stored) == 1 && ! -s /curl-args && ! -s /notices ]]
}
reset_case
/bin/rm "$ping_url_file"
refused_ping_url 'Ping address file not found'
invalid_urls=(
  ''
  'http://ping.invalid/test-only-ping-secret'
  'https://ping.invalid'
  'https://ping.invalid/test-only-ping-secret/'
  'https://ping.invalid/test-only-ping-secret?x=1'
  'https://ping.invalid/test-only-ping-secret"'
  'https://ping.invalid/test-only-ping-secret extra'
  ' https://ping.invalid/test-only-ping-secret'
  $'https://ping.invalid/test-only-ping-secret\r'
  $'https://ping.invalid/test-only-ping-secret\noutput = "/pwned"'
  'test-only-ping-secret'
)
for url in "${invalid_urls[@]}"; do
  reset_case
  printf '%s\n' "$url" > "$ping_url_file"
  refused_ping_url 'Invalid ping address'
  [[ ! -e /pwned ]]
done
reset_case
: > "$ping_url_file"
refused_ping_url 'Invalid ping address'
echo 'PASS: a missing or invalid ping address keeps the backup, sends nothing and fails the run'

reset_case
printf '%s' "$ping_url" > "$ping_url_file"
run_backup
notified success
echo 'PASS: a ping address without a final newline is accepted'

reset_case
mv /usr/local/bin/curl /tmp/curl-shim
mv /usr/bin/curl /tmp/curl-real
expect_fail
mv /tmp/curl-shim /usr/local/bin/curl
mv /tmp/curl-real /usr/bin/curl
grep -q 'curl is not installed' /test-output
[[ $(dumps happymeal) == 1 && $(stored) == 1 && ! -s /notices ]]
echo 'PASS: without curl the backup works and the run fails'

# An error answer or an unreachable service does not turn a good run into a failed one.
reset_case
echo 22 > /curl-exit
run_backup
grep -qx 'The success notice could not be sent to healthchecks.io (curl exit 22)' /test-output
notified success
[[ $(dumps happymeal) == 1 && $(stored) == 1 ]]
echo fail > /scenario
expect_fail
grep -qx 'The failure notice could not be sent to healthchecks.io (curl exit 22)' /test-output
echo 'PASS: an error of the notification service is reported and keeps the result of the backup'

# The real curl against a local port where nothing listens.
reset_case
touch /real-curl
echo https://127.0.0.1:1/test-only-ping-secret > "$ping_url_file"
run_backup
grep -qx 'The success notice could not be sent to healthchecks.io (curl exit 7)' /test-output
echo 'PASS: an unreachable service keeps the backup successful'

# The real curl against a local listener that accepts connections and never answers.
reset_case
touch /real-curl
rm -f /port
perl -MIO::Socket::INET -e '
  my $server = IO::Socket::INET->new(LocalAddr => "127.0.0.1", Listen => 16) or die;
  open(my $file, ">", "/port.new") or die;
  print $file $server->sockport;
  close $file;
  rename "/port.new", "/port";
  my @held;
  while (my $client = $server->accept) { push @held, $client }' &
listener=$!
for ((attempt=0; attempt<100; attempt++)); do [[ ! -e /port ]] || break; sleep 0.1; done
echo "https://127.0.0.1:$(cat /port)/test-only-ping-secret" > "$ping_url_file"
SECONDS=0
run_backup
elapsed=$SECONDS
kill "$listener"
grep -qx 'The success notice could not be sent to healthchecks.io (curl exit 28)' /test-output
(( elapsed >= 10 && elapsed < 60 ))
notified success
[[ $(dumps happymeal) == 1 && $(stored) == 1 ]]
echo "PASS: a service that does not answer delays the run a bounded time (${elapsed}s), with no lock"
