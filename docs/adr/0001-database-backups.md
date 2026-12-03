# ADR 0001 · Scheduled database backups

- **Date:** 2026-12-03
- **Status:** Accepted. Implemented in the repository; not yet installed on the server.
- **Story:** [49](../stories/49/README.md)
- **Operating guide (Spanish):** [Happymeal-BE/deploy/backups.md](../../Happymeal-BE/deploy/backups.md)

## Context

The household data lives in one PostgreSQL database, in one container on a homelab server
(Debian 13). Before this decision the only copies were those a deployment takes before
migrating: not scheduled, at most three, and on the same disk as the database. Losing the
server, or noticing late that data was deleted by mistake, could lose it. The server cannot
send email.

We want a daily backup, an encrypted copy outside the home, a notice when that stops working
and a restoration that can be followed by reading. Only database data is in scope, not server
configuration or secrets.

## Options considered

| Topic | Chosen | Discarded, and why |
| --- | --- | --- |
| What runs the backup | Server script and systemd timer | A job in the API or a new container: ties backups to the application or gives a container access to Docker |
| How data is copied | `pg_dump -Fc` | Copying the volume: needs PostgreSQL stopped |
| Encrypted upload | `rclone crypt` over Google Drive | `restic`: built-in retention and checks, but a second tool, its own repository format and a separate server copy |
| Retention | 7 days plus 4 earlier weeks, counted over backups that exist | Weeks overlapping the days: the oldest copy would be only 15 to 21 days old. Deleting by age: weeks of failures would delete the last good copies |
| Remote updates | Upload new files; apply retention separately | `rclone sync`: an empty server folder would empty Drive |
| Google access | Own OAuth client, `drive.file`, separate project published "In production" | The shared `rclone` client, reported as being retired; the sign-in project, where publishing would change sign-in |
| Notices | healthchecks.io | Gmail SMTP plus an Apps Script watching Drive: two pieces and a mail credential to maintain |
| What is backed up | A configuration file listing databases | Everything PostgreSQL has: would not cover a database in another container |
| Restoration check | On the owner's PC, in a temporary PostgreSQL | A temporary container on the server: assumes the server survives |
| Documentation | Guide and ADR in this repository, linked from the wiki | Only wiki pages: not versioned with the scripts |

## Decisions

### Schedule and dump

- `happymeal-backup.timer` runs the script daily at 03:30 server time. `Persistent=true` runs a
  missed backup at the next boot. The service has a start time limit of 1 hour, so that a hung
  dump cannot keep the deployment lock for ever.
- Each database is dumped to `/var/backups/happymeal/scheduled/<name>/`, readable only by root,
  and kept only if `pg_restore --list` accepts it. Names, and therefore retention days and
  weeks, are UTC.
- Dumps hold the deployment lock, so none is taken during a migration. The script waits up to
  10 minutes for it and releases it before retention and upload, which run under their own lock.
- A pending deployment recovery (`needs-recovery`) does not stop the backup: a backup every day
  comes first.
- The whole list is validated first; one invalid line stops the run with no dump. After that, a
  failure of one database does not stop the others, but the run ends as failed.

### Retention and Drive copy

- Server and Drive keep the newest backup of each of the last 7 days that have one, plus the
  newest of each of the 4 most recent earlier weeks (Monday to Sunday) that have one. With
  daily backups that is 11 files. Local retention runs even if that day's dump failed.
- Every local backup missing in Drive is uploaded, so a failed upload is retried. Files are
  never overwritten, and are verified with `rclone cryptcheck`. Drive retention runs for a
  database only after that verification. A remote copy that differs from the local one
  therefore blocks it until someone resolves it.
- The script uploads only through the `happymeal-crypt` remote, and refuses it unless it
  encrypts contents, file names and folder names with its own password and salt (no example
  placeholders). `RCLONE_*` environment variables are ignored.
- A run fails if local or Drive retention would remove the copy it has just made, which points
  to a wrong clock or wrong dates.
- Files removed from Drive go to its trash.

### Notices, installation and secrets

- The script pings healthchecks.io: success only after a fully good run, failure otherwise. A
  notice that cannot be sent does not change the result. The check is to be configured with a
  period of 1 day and a grace time of 1 day.
- A separate installer, `deploy/backup/install.sh`, keeps `install.sh` and deployments
  independent of the backup setup. It keeps an existing list and secrets and enables the timer.
  Until Drive and the ping address are configured, each run keeps the local backup and ends as
  failed, so a half-configured server is visible.
- The list, `rclone.conf` and the ping address are root-only files in `/etc/happymeal/backup/`.
  The password and salt must also be kept outside the server (Bitwarden and paper at home).

## Consequences and limits

- **Nothing has been verified on the real server or on Google Drive.** As of 2026-12-03 the
  tests use disposable containers, a local folder instead of Drive and simulated notices.
  Installation, the first scheduled run, the OAuth authorization (also after 7 days),
  publishing the Google app, healthchecks.io limits and emails, and restoring a real Drive copy
  are all pending.
- healthchecks.io emails only when the check **changes state**: on a failure, or after about 48
  hours without a success. While it stays down there is no new email for each failure.
- Up to one day of changes can be lost, more while backups fail.
- **Without the password and the salt the Drive copies cannot be recovered.** Local copies are
  not encrypted.
- Not backed up: `runtime.env`, passwords, keys, certificates and server, router or provider
  configuration. They are created again by following the guide. The pre-migration dumps of the
  deployment are not uploaded.
- Because backups continue during `needs-recovery`, damaged data can gradually replace good
  copies; disable the timer until the data is resolved.
- A deployment that coincides with a long dump waits up to 10 minutes and then fails.
- A deployment does not update these scripts or units; an administrator reinstalls them.
- Retention stops without deleting if a backup name holds an impossible date. Copies of a
  database removed from the list stay where they are. The Drive trash uses quota until emptied.
- Accepted theoretical limit: with a wrong clock, two overlapping runs and later-dated copies
  only in Drive, one run can report success; the other run and later ones fail.
- Recovery is manual and must be rehearsed: the guide asks for a restoration check every three
  months.

## Adding a database

Add one line, `name container user database`, to `/etc/happymeal/backup/databases.conf` on the
server and to [databases.conf](../../Happymeal-BE/deploy/backup/databases.conf) in the
repository, since the installer never replaces the installed list. It covers PostgreSQL in a
Docker container on the server. Then run one backup and try restoring it. Requirements and
steps: [Añadir una base de datos](../../Happymeal-BE/deploy/backups.md#añadir-una-base-de-datos).
