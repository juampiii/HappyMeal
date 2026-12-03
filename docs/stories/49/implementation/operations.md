# Operational requirements · 49 · Scheduled database backups

What the change needs outside the code. Never write secret values here.

## How the repository deploys today

A push to `develop` runs `.github/workflows/testing.yml`: tests, image publication and a
restricted SSH command that runs `happymeal-deploy` on the homelab server. Success means `/health`
of the API answers and the `web` container is healthy. Files under `Happymeal-BE/deploy/` reach the
server only when an administrator installs them. See `Happymeal-BE/deploy/README.md`.

## Requirements

None of these is needed before merging: nothing runs until the owner installs the backups. The
owner chose to install from the story branch before the final pull request is merged.

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | `rclone` and `curl` packages installed (apt access needed) | Server | Administrator | Step 4 | `rclone version`, `curl --version` |
| 2 | Google Cloud project of its own, Google Drive API enabled, published "In production", OAuth client of type Desktop app, `drive.file` scope | Google account | Owner | Step 4 | Upload still works more than 7 days after authorizing |
| 3 | `rclone` remotes (Drive and `crypt`) in `/etc/happymeal/backup/rclone.conf`; holds the OAuth client secret, token, encryption password and salt | Server | Owner | Step 4 | Owner `root`, mode `600`; a manual run uploads and verifies |
| 4 | Encryption password and salt saved in Bitwarden and on paper at home; OAuth client id and secret saved in Bitwarden | Owner | Owner | Step 4 | Used for the restoration of step 6 |
| 5 | healthchecks.io check, period 1 day, grace 1 day, email notice; ping address (secret) in `/etc/happymeal/backup/ping-url` | healthchecks.io and server | Owner | Step 4 | Owner `root`, mode `600`; a forced failure sends an email |
| 6 | Backup installer run. It requires `docker`, `flock`, systemd and a running `happymeal-postgres` | Server | Administrator | Step 4 | `systemctl list-timers`; a new dump the next day |
| 7 | Outbound HTTPS and DNS to Google (accounts, OAuth and Drive APIs) and to `hc-ping.com` | Server network | Administrator | Step 4 | A manual run uploads and pings |
| 8 | SSH local forwarding of port 53682 for the administrator account, to authorize Drive from the PC (fallback: `rclone authorize` on the PC) | Server SSH | Administrator | Step 4 | The browser authorization completes |
| 9 | Server clock correct and synchronized; with a wrong one the runs fail | Server | Administrator | Step 4 | `timedatectl` |
| 10 | PowerShell 7, Docker Desktop, `rclone`, and access to Drive and `ghcr.io` | Owner's PC | Owner | Steps 4 and 6 | `rclone version`, `docker version` |
| 11 | Quarterly calendar reminder to repeat the restoration check | Owner | Owner | Step 6 | Reminder exists |
| 12 | Server change recorded in the HomePiLab wiki (Spanish and English) and links in the Azure DevOps wiki | Wikis | Orchestrator, after owner approval | After step 4 | Pages published |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The backup takes the deployment lock while dumping | A deployment that coincides waits (up to 10 minutes) | The lock is released before uploading |
| New subfolder `/var/backups/happymeal/scheduled/` | None: deployment retention looks only at the top folder | Covered by a test |
| Second lock `/var/lib/happymeal-deploy/state/backup-upload.lock` | None: only backup runs use it | Not applicable |
| Two new CI steps in the `test` job (backup tests and installer test) | A failure blocks publication and deployment, as any test | Run on the final pull request |

## Recovery

Backups and deployment are independent. Disabling the timer leaves the application as it was.
Failures are read with `journalctl -u` of the backup service. The guide is
`Happymeal-BE/deploy/backups.md` (written in this story).
