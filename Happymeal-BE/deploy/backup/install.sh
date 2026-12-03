#!/bin/bash
# Admin installation of the scheduled backups, independent of ../install.sh and of the
# deployment. Does not deploy, migrate, stop or recreate services.
set -euo pipefail
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
umask 077
[[ $EUID == 0 ]] || { echo 'Run with sudo bash install.sh' >&2; exit 1; }
source_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
# Check everything before changing anything.
for tool in docker flock systemctl; do
  command -v "$tool" >/dev/null || { echo "Required command not found: $tool" >&2; exit 1; }
done
for file in happymeal-backup databases.conf happymeal-backup.service happymeal-backup.timer; do
  [[ -s $source_dir/$file ]] || { echo "Missing file: $source_dir/$file" >&2; exit 1; }
done
bash -n "$source_dir/happymeal-backup"
[[ $(docker inspect -f '{{.State.Running}}' happymeal-postgres) == true ]] || {
  echo 'The happymeal-postgres container must be running' >&2; exit 1;
}
# An existing /etc/happymeal belongs to the deployment installation and is left as it is.
[[ -d /etc/happymeal ]] || install -d -o root -g root -m 700 /etc/happymeal
install -d -o root -g root -m 700 /etc/happymeal/backup
# The installed list may have been edited on the server: never replace it.
if [[ ! -e /etc/happymeal/backup/databases.conf ]]; then
  install -o root -g root -m 600 "$source_dir/databases.conf" /etc/happymeal/backup/databases.conf
fi
chown root:root /etc/happymeal/backup/databases.conf
chmod 600 /etc/happymeal/backup/databases.conf
# The Drive authorization and the ping address are created by the administrator and may not
# exist yet. They hold secrets: only their protection is restored.
for secret in /etc/happymeal/backup/rclone.conf /etc/happymeal/backup/ping-url; do
  if [[ -e $secret ]]; then
    chown root:root "$secret"
    chmod 600 "$secret"
  fi
done
install -o root -g root -m 755 "$source_dir/happymeal-backup" /usr/local/sbin/happymeal-backup
for unit in happymeal-backup.service happymeal-backup.timer; do
  install -o root -g root -m 644 "$source_dir/$unit" "/etc/systemd/system/$unit"
done
systemctl daemon-reload
systemctl enable happymeal-backup.timer
# Restart also starts it, and applies a changed schedule to an already active timer.
systemctl restart happymeal-backup.timer
echo 'Installed. The backup runs daily at 03:30 server time; no backup has been run.'
echo 'The Drive copy needs rclone and /etc/happymeal/backup/rclone.conf (see rclone.conf.example);'
echo 'without them each run keeps the local backup and ends as failed.'
echo 'The notices need curl and /etc/happymeal/backup/ping-url (root only, mode 600): one line'
echo 'with the healthchecks.io ping address, which is a secret. Without it no notice is sent and'
echo 'each run ends as failed.'
echo 'Run one now: sudo systemctl start happymeal-backup.service'
echo 'Read its log: sudo journalctl -u happymeal-backup.service'
