# 49 · Back up the database every day, keep a copy off the server and prove it can be restored

**Issue:** [#49](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/49) · refined story: [story.en.md](story.en.md) ([Spanish](story.es.md))
**Plan date:** 2026-12-03
**Plan status:** Agreed (2026-12-03, [#47](https://github.com/juampiii/HappyMeal/pull/47))
**Story status:** Delivered, partly verified; later checks in [Task 50](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/50)
**Last review:** 2026-12-03
**Origin:** Plan made before the work

## 1. Objective

The household data lives in one PostgreSQL database on the homelab server. The only copies today
are the ones a deployment takes before migrating: they are not scheduled, there are at most
three, and they are on the same disk as the database. Losing the server, or deleting data by
mistake and noticing late, can lose it. We want a backup every day, an encrypted copy outside
the home, a notice when that stops working and a restoration that has really been tried.

Once installed, nothing has to be started by hand. The owner only hears from it when something
fails or no good backup has happened for 48 hours, and repeats a restoration check every three
months with a written procedure. Only the data in the database is backed up; server
configuration and secrets are set up again by following the procedure. Household data export
(#41) is a different story.

## 2. Context

- Production is `compose.testing.yml` on a Debian 13 homelab server, with one `postgres:18-alpine`
  container (`happymeal-postgres`) and one database, `happymeal`.
- `happymeal-deploy` stops the API, dumps the database with `pg_dump -Fc` into
  `/var/backups/happymeal` and keeps the last three `*.dump` files **of that folder**, without
  looking into subfolders. It holds `/var/lib/happymeal-deploy/state/lock` while it works.
- A restoration of one of those dumps into a temporary database on the server was tried on
  2026-11-23. Nothing has been restored away from the server.
- The files under `Happymeal-BE/deploy/` reach the server only when an administrator installs
  them. A deployment changes images, not scripts.
- The server cannot send email today.
- The Google Cloud project used for HappyMeal sign-in has its consent screen in testing mode,
  where authorizations expire after 7 days.
- The HomePiLab repository requires every server change to be recorded in its wiki, in Spanish
  and English.

### Impact on what is already deployed

- **The application does not change.** No code, database, endpoint or Compose change. Merging into
  `develop` runs the usual deployment with the same behaviour.
- **Nothing runs until the owner installs it.** The backup has its own installer, so a missing
  Drive authorization or notice address can never make `install.sh` or a deployment fail
  (step 4).
- **The pre-migration backups stay as they are.** The scheduled ones go to a subfolder, which the
  deployment retention does not touch (step 1).
- **Backup and deployment can coincide.** The dump takes the same lock as the deployment, so a
  dump is never taken in the middle of a migration. The lock is released before uploading; a
  deployment waits for it up to 10 minutes (step 1).

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| A script on the server run daily by a systemd timer with `Persistent=true` | It runs after a missed hour if the server was off, and needs nothing from the application | A job inside the API or a new container: ties backups to the application or gives a container access to Docker |
| `pg_dump -Fc` of each database, checked with `pg_restore --list` | Same format already used and restored once; it can be taken while the API is running | Copying the volume: needs PostgreSQL stopped |
| `rclone` with a `crypt` remote over Google Drive | One tool encrypts and uploads; files downloaded from the Drive website can be decrypted with just the password, without any authorization | `restic`: built-in retention and checks, but a second tool, its own repository format and a separate server copy |
| Same retention on both sides: the newest backup of each of the last 7 days that have one, plus the newest of each of the 4 most recent earlier weeks (Monday to Sunday) that have one. A week with any of those 7 days does not count among the 4. With daily backups: 11 files, the oldest 28 to 34 days old | Covers business rule 5, leaves about a month to notice a mistake, and never empties the folder because backups stopped | Letting the 4 weeks overlap the 7 days: 9 files, the oldest only 15 to 21 days old. Deleting by age: after weeks of failures it would delete the last good copies |
| Upload new files and apply retention to Drive separately; never mirror the server folder | A reinstalled or emptied server must not delete the copies in Drive | `rclone sync`: an empty server folder would empty Drive |
| `drive.file` access with an OAuth client of its own, in a separate Google Cloud project published "In production" | The server can only touch files it created, and the authorization should not expire every 7 days; the sign-in project stays as it is | The shared `rclone` client: reported as being retired. Reusing the sign-in project: publishing it changes sign-in |
| healthchecks.io, free plan, for the notices | An outside service also notices a server that is off or lost; the server holds no email password and sends no household data | Gmail SMTP from the server plus an Apps Script watching Drive: no new provider, but two pieces and a mail credential to maintain |
| The list of databases is a configuration file on the server | Business rule 9: a later story adds a line instead of changing the script | Backing up everything PostgreSQL has: would not cover a database in another container |
| Restoration is tried on the owner's PC, in a temporary PostgreSQL with Docker Desktop | It proves recovery without the server and cannot touch the real data | A temporary container on the server: assumes the server survives |
| Restoration guide and an ADR in this repository, linked from the Azure DevOps wiki; a short entry in the HomePiLab wiki | They survive the loss of the server and are versioned with the scripts. Answers the open question of rule 10 | Only wiki pages: not versioned with the scripts |

### Pending doubts

| Doubt | How it will be resolved | Step that depends on it |
| --- | --- | --- |
| Does the `rclone` version packaged in Debian 13 authorize and work with Drive as needed? | Try it while writing the tests and during installation; if not, agree on another source for the package | 2, 4 |
| Does Google let this app be published without review, and does the authorization last beyond 7 days? | Publish it during installation and check a scheduled upload more than 7 days after authorizing | 4, 6 |
| Do the free plan limits and email notices of healthchecks.io still fit? | Check them when the owner creates the account | 3, 4 |

## 4. Overview of the steps

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Take a daily database backup on the server with retention | Backup script, database list, systemd timer, installer and tests in CI | A dated dump of each listed database appears every day and old ones are removed |
| 2 · Copy each backup encrypted to Google Drive | Upload, verify and apply retention through `rclone crypt` | The same backups are in Drive, unreadable without the password |
| 3 · Email the owner when backups fail or stop | Report success and failure to healthchecks.io | An email arrives on a failure and after 48 hours without a good backup |
| 4 · Activate the backups on the homelab server | Create the accounts and secrets, install, run and check | Real backups run by themselves, on the server and in Drive |
| 5 · Write the restoration procedure and the backup ADR | Guide, decision record and links | Someone can restore, set up secrets again and add a database by reading them |
| 6 · Restore a Drive copy on the owner's PC | Follow the guide in a clean environment | The data of a real backup is queried away from the server |

```mermaid
flowchart TD
    P1["1. Take a daily database backup on the server with retention"] --> P2["2. Copy each backup encrypted to Google Drive"]
    P1 --> P3["3. Email the owner when backups fail or stop"]
    P2 --> P4["4. Activate the backups on the homelab server"]
    P3 --> P4
    P2 --> P5["5. Write the restoration procedure and the backup ADR"]
    P3 --> P5
    P4 --> P6["6. Restore a Drive copy on the owner's PC"]
    P5 --> P6
```

## 5. Description of the steps

### Step 1 · Take a daily database backup on the server with retention

**What we want to achieve**

A backup that happens without anyone starting it, so at most one day of changes can be lost.

**What we will do**

- Add a backup script, a database list (name, container, user, database), a systemd service and
  daily timer and a separate installer under `Happymeal-BE/deploy/backup/`.
- Write each dump to `/var/backups/happymeal/scheduled/<name>/`, readable only by root, and keep
  it only after `pg_restore --list` accepts it.
- Take the deployment lock only while dumping.
- Apply the retention of 7 days plus 4 earlier weeks. A failure of one database does not stop the others,
  but the run ends as failed.
- Add tests with a real temporary PostgreSQL, covering retention and failures, to the CI workflow.

**What you need to understand**

A systemd timer is the server's scheduler. `Persistent=true` runs a missed execution when the
server starts again.

**How we will check it is done**

- Tests show a restorable dump, and that with many dated files exactly the expected ones remain.
- A failed or empty dump leaves no file and the run ends as failed.
- The deployment tests still pass, and its retention does not delete scheduled backups.

**Result this step leaves**

Scripts, timer, installer and tests in `Happymeal-BE/deploy/backup/`.

### Step 2 · Copy each backup encrypted to Google Drive

**What we want to achieve**

A copy that survives the loss of the server or the house.

**What we will do**

- Upload every local backup that Drive does not have yet, so a failed upload is retried the next
  day.
- Verify the uploaded files against the local ones (`rclone cryptcheck`).
- Apply the same retention to Drive.
- Keep the local backup whatever happens with the upload.

**What you need to understand**

`rclone crypt` encrypts on the server before uploading. Google only stores unreadable content and
names. Without the password and salt nobody can recover the files, including us.

**How we will check it is done**

- Tests with a local folder as destination show encrypted files that decrypt to the originals.
- With the destination unavailable the local backup remains and the run ends as failed; the next
  run uploads it.
- An empty server folder does not delete anything at the destination.

**Result this step leaves**

Upload and remote retention in the backup script, and an example configuration without secrets.

### Step 3 · Email the owner when backups fail or stop

**What we want to achieve**

The owner learns about a problem without looking for it.

**What we will do**

- Ping healthchecks.io when every database has been backed up, uploaded and verified; ping its
  failure address otherwise.
- Configure the check with a period of 1 day and a grace time of 1 day, so silence for 48 hours
  sends an email.

**What you need to understand**

This is a "dead man's switch": the outside service expects a call and complains when it does not
arrive. That is why it also covers a server that is switched off. The ping address is a secret.

**How we will check it is done**

- Tests show a success ping only after a fully good run, and a failure ping in every other case.
- A notification service that does not answer does not break the backup.

**Result this step leaves**

Notices in the backup script. The ping address stays in a root-only file on the server.

### Step 4 · Activate the backups on the homelab server

**What we want to achieve**

The real data is protected.

**What we will do**

- Owner: create the Google Cloud project and OAuth client, authorize with the household's shared
  Drive account, create the healthchecks.io account, and save the encryption password and salt in
  Bitwarden and on paper at home.
- Install `rclone` and run the backup installer as administrator, following the guide.
- Run one backup by hand, then check the first scheduled one.
- Force a failure to see that the email arrives.
- Record the change in the HomePiLab wiki in both languages.

**How we will check it is done**

- A scheduled run leaves a new dump on the server and its encrypted copy in Drive.
- The owner reports receiving the failure email.
- The next deployment finishes as usual.

**If something fails**

Read `journalctl -u` of the backup service. Backups and deployment are independent: disabling the
timer leaves the application as it was.

**Result this step leaves**

Active timer on the server, root-only configuration under `/etc/happymeal/backup/` and the
installation record.

### Step 5 · Write the restoration procedure and the backup ADR

**What we want to achieve**

Months later, or after losing the server, the data can be recovered by reading.

**What we will do**

- `Happymeal-BE/deploy/backups.md`: how it works, installation, where to look when it fails,
  restoration from Drive, how to create again each setting and secret that is not backed up, how
  to add a database, and the quarterly check.
- `docs/adr/0001-database-backups.md` with the decisions of section 3.
- Update the deployment guide where it says that the only copies are on the server, and link the
  documents from the Azure DevOps wiki.

**How we will check it is done**

- The guide covers each acceptance criterion of the story that depends on a person following it.
- Step 6 is done following only the guide, and what was missing is corrected.

**Result this step leaves**

Guide, ADR and links.

### Step 6 · Restore a Drive copy on the owner's PC

**What we want to achieve**

Evidence that the copies are usable, as business rule 7 requires before closing.

**What we will do**

- Download a copy from Drive, decrypt it with the password from Bitwarden and restore it into a
  new temporary PostgreSQL on the PC.
- Query the data, create new settings and secrets as the guide says and start the published API
  image against the restored database.
- Delete the temporary containers and decrypted files.
- Check that a scheduled upload still works more than 7 days after authorizing.
- Owner: add a quarterly calendar reminder to repeat the check.

**How we will check it is done**

- The recipes of that backup are there, and `/health` of the temporary API answers.
- The real database was not touched.
- The owner records date, backup used and result. Sign-in on the restored copy is not tried.

**Result this step leaves**

Restoration record in this story.

## 6. Story closing

The original plan stays in the sections above.

### Final result

Delivered on 2026-12-03. The server takes a daily backup of the database, keeps an encrypted
copy in the household's Google Drive and reports each run to healthchecks.io. A copy downloaded
from Drive was restored on the owner's PC with only the password and salt.

The story is **partly verified**: no scheduled run had happened yet (only manual ones), and the
upload had not been seen working more than 7 days after authorizing. Both are in
[Task 50](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/50).

Pull requests: [#47](https://github.com/juampiii/HappyMeal/pull/47) (plan),
[#48](https://github.com/juampiii/HappyMeal/pull/48) (implementation) and
[#50](https://github.com/juampiii/HappyMeal/pull/50) (guide fixes), into the story branch;
[#49](https://github.com/juampiii/HappyMeal/pull/49) into `develop`, merge commit `83bcce2`.
The deployment of the merge succeeded on its first run
([run 47130736063](https://github.com/juampiii/HappyMeal/actions/runs/47130736063)), with no
manual recovery.

### Changes from the original plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 6 | The upload more than 7 days after authorizing is checked before closing the story | Checked later, in Task 50 | Owner's decision |

The server was installed from the story branch before the final pull request, so that problems
could be fixed before `develop`. Other choices the plan left open are in
[implementation/decisions.md](implementation/decisions.md).

### Validation performed

Verified:

- Locally, in disposable containers: backup tests (46 passed), backup installer test with
  `systemd-analyze verify`, deployment tests and deployment installer test. Independent review
  of each substep and of the whole branch.
- CI of the final pull request: no failed checks.
- Restoration on the owner's PC ([record](implementation/step6-evidence.md)): `pg_restore` ended
  with 0, the migration image found the database up to date, `/health` answered `200 Healthy`,
  `/api/recipes` without a token `401`; 7 recipes and 2 members.
- CI of the merge commit: tests, publication and deployment succeeded, with the backups already
  installed on the server. The deploy log ends with `Deployment healthy`.
- Read-only requests after the deployment: `/` 200 and `/api/recipes` without a token 401.

Reported by the owner, not seen in this closing ([record](implementation/step4-evidence.md)):

- Installation on the server with root-only configuration, and Drive authorized.
- A manual run uploaded and verified its dump.
- A forced failure kept the local dump and sent the email; the check recovered afterwards.
- The 7 recipes of the restored copy are the expected ones.

Not verified: the first scheduled run, the upload after 7 days, the email after 48 hours without
a good backup, retention on real files over several weeks, restoration with method A of the
guide (`rclone` authorized on the PC), sign-in on a restored copy and rebuilding a lost server.

### Pending work and limitations

- [Task 50](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/50), under
  [story 51](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/51) (pending items before
  the MVP): first scheduled run and upload from 2026-12-11.
- Quarterly restoration check, first about March 2027: a routine recorded in the guide. The
  owner reports that the calendar reminder exists.
- healthchecks.io emails only when the check changes state: while it stays down there is no new
  email for each failure.
- Without the password and the salt the Drive copies cannot be recovered. Local copies are not
  encrypted.
- Up to one day of changes can be lost, more while backups fail.
- Backups continue while a deployment is pending recovery, so damaged data can gradually replace
  good copies.
- A deployment does not update the backup scripts or units; an administrator reinstalls them.
- Accepted theoretical limit: with a wrong clock, two overlapping runs and later-dated copies
  only in Drive, one run can report success.
- The wiki links of step 5 and the HomePiLab record of step 4 are published separately.

## 7. Final technical reference

| Topic | Reference |
| --- | --- |
| Script, units, installer and tests | [Happymeal-BE/deploy/backup/](../../../Happymeal-BE/deploy/backup/) |
| Operation, failures, restoration, secrets, adding a database | [backups guide](../../../Happymeal-BE/deploy/backups.md) (Spanish) |
| Decisions | [ADR 0001](../../adr/0001-database-backups.md) |
| Schedule | `happymeal-backup.timer`, daily at 03:30 server time |
| Server configuration (root only) | `/etc/happymeal/backup/`: `databases.conf` (what is copied), `rclone.conf` (Drive access and encryption), `ping-url` (notice address) |
| Backups | `/var/backups/happymeal/scheduled/<name>/` and the Drive folder `happymeal-backups` |
| Outside the repository | Own Google Cloud project with `drive.file`, healthchecks.io check, password and salt in Bitwarden and on paper |
| Operational requirements | [implementation/operations.md](implementation/operations.md) |

## 8. Keywords

backup, restore, PostgreSQL, pg_dump, rclone, crypt, Google Drive, systemd timer, healthchecks.io,
retention, disaster recovery, homelab
