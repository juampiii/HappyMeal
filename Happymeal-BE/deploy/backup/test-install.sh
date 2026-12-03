#!/bin/bash
# Run ONLY inside a disposable container, from the repository root:
#
#   docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 \
#     --mount "type=bind,source=$PWD/Happymeal-BE/deploy/backup,target=/source,readonly" \
#     debian:trixie-slim -c \
#     'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd >/dev/null && bash /source/test-install.sh'
#
# docker and systemctl are test doubles; systemd-analyze is the real one.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_BACKUP_TEST:-} == 1 ]] || exit 2

config=/etc/happymeal/backup/databases.conf
units=/etc/systemd/system

install -d /usr/local/bin /usr/local/sbin
write_docker() {
  cat > /usr/local/bin/docker <<'MOCK'
#!/bin/sh
printf '%s\n' "$*" >> /tmp/docker-calls
case "$*" in
  'inspect -f {{.State.Running}} happymeal-postgres') cat /tmp/postgres-running ;;
  *) echo "Unexpected Docker call: $*" >&2; exit 1 ;;
esac
MOCK
  chmod 755 /usr/local/bin/docker
}
cat > /usr/local/bin/systemctl <<'MOCK'
#!/bin/sh
printf '%s\n' "$*" >> /tmp/systemctl-calls
MOCK
chmod 755 /usr/local/bin/systemctl
write_docker
echo true > /tmp/postgres-running
: > /tmp/docker-calls
: > /tmp/systemctl-calls

snapshot() { find /etc /usr/local /var/lib /var/backups -printf '%p %y %m %u %g %s %T@\n' | sort; }
# refused <message> [installer]: the installation fails and changes nothing.
refused() {
  snapshot > /tmp/before
  if bash "${2:-/source/install.sh}" >/tmp/install-log 2>&1; then
    echo 'Expected installation failure' >&2; exit 1
  fi
  grep -q "$1" /tmp/install-log || { cat /tmp/install-log >&2; exit 1; }
  snapshot > /tmp/after
  diff /tmp/before /tmp/after
  [[ ! -s /tmp/systemctl-calls ]]
}

for script in /source/install.sh /source/happymeal-backup; do bash -n "$script"; done

rm /usr/local/bin/docker
refused 'Required command not found: docker'
write_docker
echo false > /tmp/postgres-running
refused 'happymeal-postgres container must be running'
echo true > /tmp/postgres-running
for missing in happymeal-backup databases.conf happymeal-backup.service happymeal-backup.timer; do
  rm -rf /tmp/incomplete
  cp -r /source /tmp/incomplete
  rm "/tmp/incomplete/$missing"
  refused "Missing file: /tmp/incomplete/$missing" /tmp/incomplete/install.sh
done
[[ ! -e /etc/happymeal && ! -e /usr/local/sbin/happymeal-backup ]]
echo 'PASS: a missing prerequisite changes nothing'

# Neither rclone nor its configuration exist here: the installation does not need them.
if command -v rclone >/dev/null; then exit 1; fi
bash /source/install.sh >/tmp/install-log
cmp /source/happymeal-backup /usr/local/sbin/happymeal-backup
cmp /source/databases.conf "$config"
[[ ! -e /etc/happymeal/backup/rclone.conf && ! -e /etc/happymeal/backup/ping-url ]]
grep -q '/etc/happymeal/backup/ping-url' /tmp/install-log
[[ $(stat -c '%a %U %G' /usr/local/sbin/happymeal-backup) == '755 root root' ]]
[[ $(stat -c '%a %U %G' /etc/happymeal) == '700 root root' ]]
[[ $(stat -c '%a %U %G' /etc/happymeal/backup) == '700 root root' ]]
[[ $(stat -c '%a %U %G' "$config") == '600 root root' ]]
for unit in happymeal-backup.service happymeal-backup.timer; do
  cmp "/source/$unit" "$units/$unit"
  [[ $(stat -c '%a %U %G' "$units/$unit") == '644 root root' ]]
done
diff <(printf '%s\n' 'daemon-reload' 'enable happymeal-backup.timer' 'restart happymeal-backup.timer') \
  /tmp/systemctl-calls
echo 'PASS: installs root-owned files, reloads systemd and enables and starts the timer'

# Verify the installed units with the real systemd. Docker is not installed here, so a
# stand-in provides the unit that the service waits for.
printf '[Service]\nExecStart=/usr/local/bin/docker\n' > /tmp/docker.service
install -m 644 /tmp/docker.service "$units/docker.service"
systemd-analyze verify "$units/happymeal-backup.service" "$units/happymeal-backup.timer" \
  >/tmp/verify-log 2>&1 || { cat /tmp/verify-log >&2; exit 1; }
# Unknown settings are only warnings, which do not change the exit code.
if grep -q 'happymeal' /tmp/verify-log; then cat /tmp/verify-log >&2; exit 1; fi
rm "$units/docker.service"
for setting in 'Type=oneshot' 'User=root' 'ExecStart=/usr/local/sbin/happymeal-backup' \
  'TimeoutStartSec=1h' 'StandardOutput=journal' 'StandardError=journal'; do
  grep -qx "$setting" "$units/happymeal-backup.service"
done
grep -qxF 'OnCalendar=*-*-* 03:30:00' "$units/happymeal-backup.timer"
grep -qx 'Persistent=true' "$units/happymeal-backup.timer"
grep -qx 'WantedBy=timers.target' "$units/happymeal-backup.timer"
echo 'PASS: systemd accepts the units: daily persistent timer and bounded oneshot service'

# An edited list survives, with its protection restored; the deployment files are untouched.
echo 'other other-postgres happymeal other' >> "$config"
cp "$config" /tmp/edited-list
chmod 644 "$config"
rclone_config=/etc/happymeal/backup/rclone.conf
echo '# test-only' > "$rclone_config"
chmod 644 "$rclone_config"
ping_url_file=/etc/happymeal/backup/ping-url
echo 'https://ping.invalid/test-only' > "$ping_url_file"
cp "$ping_url_file" /tmp/ping-url
chown nobody "$ping_url_file"
chmod 644 "$ping_url_file"
echo 'test-only' > /etc/happymeal/runtime.env
echo 'test-only' > /etc/happymeal/compose.testing.yml
echo 'test-only' > /usr/local/sbin/happymeal-deploy
chmod 750 /etc/happymeal
deployment_files() {
  stat -c '%n %a %U %G %s %Y' /etc/happymeal /etc/happymeal/runtime.env \
    /etc/happymeal/compose.testing.yml /usr/local/sbin/happymeal-deploy
}
deployment_files > /tmp/deployment-before
echo 'outdated' > /usr/local/sbin/happymeal-backup
: > /tmp/systemctl-calls
bash /source/install.sh >/tmp/install-log
cmp /tmp/edited-list "$config"
[[ $(stat -c '%a %U %G' "$config") == '600 root root' ]]
cmp /source/happymeal-backup /usr/local/sbin/happymeal-backup
[[ $(cat "$rclone_config") == '# test-only' && $(stat -c '%a %U %G' "$rclone_config") == '600 root root' ]]
cmp /tmp/ping-url "$ping_url_file"
[[ $(stat -c '%a %U %G' "$ping_url_file") == '600 root root' ]]
if grep -q 'ping.invalid' /tmp/install-log; then exit 1; fi
deployment_files > /tmp/deployment-after
diff /tmp/deployment-before /tmp/deployment-after
[[ $(wc -l < /tmp/systemctl-calls) == 3 ]]
# The only Docker call the installer ever makes is the read-only check.
[[ $(sort -u /tmp/docker-calls) == 'inspect -f {{.State.Running}} happymeal-postgres' ]]
echo 'PASS: repeated installation keeps the edited list and secrets, not the deployment'
