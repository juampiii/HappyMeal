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
| 1 | `rclone` package installed | Server | Administrator | Step 4 | `rclone version` |
| 2 | Google Cloud project of its own, published "In production", with an OAuth client and `drive.file` access | Google account | Owner | Step 4 | Upload still works more than 7 days after authorizing |
| 3 | `rclone` remotes (Drive and `crypt`) in a root-only file under `/etc/happymeal/backup/`; holds the OAuth client secret, token, encryption password and salt | Server | Owner | Step 4 | Owner `root`, mode `600`; a manual run uploads and verifies |
| 4 | Encryption password and salt saved in Bitwarden and on paper at home | Owner | Owner | Step 4 | Used for the restoration of step 6 |
| 5 | healthchecks.io check, period 1 day, grace 1 day, email notice; ping address (secret) in a root-only file | healthchecks.io and server | Owner | Step 4 | A forced failure sends an email |
| 6 | Backup installer run: script, database list, systemd service and timer | Server | Administrator | Step 4 | `systemctl list-timers`; a new dump the next day |
| 7 | `rclone` on the owner's PC, to authorize and to restore | Owner's PC | Owner | Steps 4 and 6 | `rclone version` |
| 8 | Quarterly calendar reminder to repeat the restoration check | Owner | Owner | Step 6 | Reminder exists |
| 9 | Server change recorded in the HomePiLab wiki (Spanish and English) and links in the Azure DevOps wiki | Wikis | Orchestrator, after owner approval | After step 4 | Pages published |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The backup takes the deployment lock while dumping | A deployment that coincides waits (up to 10 minutes) | The lock is released before uploading |
| New subfolder `/var/backups/happymeal/scheduled/` | None: deployment retention looks only at the top folder | Covered by a test |

## Recovery

Backups and deployment are independent. Disabling the timer leaves the application as it was.
Failures are read with `journalctl -u` of the backup service. The guide is
`Happymeal-BE/deploy/backups.md` (written in this story).
