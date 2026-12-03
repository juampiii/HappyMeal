# Decisions · 49 · Scheduled database backups

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-03 | The plan counts as agreed although its status line still says "Proposed" | The line says merging the plan pull request agrees it; PR 47 was merged by the owner | Ask to edit the status first | Not applicable | Orchestrator |
| 2 | 2026-12-03 | One `iac` role in this repository; substeps 1a, 1b, 1c, 2, 3, 5a, 5b. Steps 4 and 6 are done by the owner following the guide | No application code changes | Separate backend role | Not applicable | User |
| 3 | 2026-12-03 | Commits, push, pull requests, local tests with Docker and automatic cleanup of local resources are allowed | Asked at intake | CI only | Not applicable | User |
| 4 | 2026-12-03 | Steps 4 and 6 happen before the final pull request, installing from the story branch | Problems are fixed before reaching `develop` | Install after the merge | Merge the final pull request earlier | User |
| 5 | 2026-12-03 | The orchestrator drafts the wiki texts after activation and publishes only after approval | Asked at intake | Owner writes them | Not applicable | User |
| 6 | 2026-12-03 | The timer runs daily at 03:30 server time, with `Persistent=true` | Low use hour; easy to change | Midnight (`daily`) | Edit the timer and reinstall | Orchestrator |
| 7 | 2026-12-03 | Dump names carry a UTC timestamp; retention days and weeks are UTC | Matches the deployment dump names and avoids clock changes | Server local time | Change the script | Orchestrator |
| 8 | 2026-12-03 | A backup still runs while `needs-recovery` exists | Rule 1: back up every day. The earlier weekly copies remain for about a month | Skip until recovery | Add the check to the script | Orchestrator |
| 9 | 2026-12-03 | The backup waits for the deployment lock up to 10 minutes, then fails the run | Same wait as the deployment | Wait forever | Change the script | Orchestrator |
| 10 | 2026-12-03 | The installer keeps an existing database list and secrets and enables the timer. A run without a configured Drive destination or ping address keeps the local backup and ends as failed | A half-configured server must be visible, not silently incomplete | Enable the timer only when everything is configured | Change installer and script | Orchestrator |
| 11 | 2026-12-03 | Drive retention is applied only after the upload of that database is verified | Never delete remote copies in a run that could not add one | Apply it always | Change the script | Orchestrator |
| 12 | 2026-12-03 | Tests run the real script in a disposable Debian 13 based PostgreSQL container, with a `docker` shim and a local folder as `rclone` destination | Same pattern as `test-deploy.sh`, no Docker socket; also exercises the Debian 13 `rclone` | Mount the Docker socket | Change the test | Orchestrator |
| 13 | 2026-12-03 | `.gitattributes` forces LF for `Happymeal-BE/deploy/backup/**` | The current rule does not cover subfolders | Rely on local Git settings | Remove the line | Orchestrator |
| 14 | 2026-12-03 | The whole database list is validated before anything runs; one invalid line, a repeated name or an empty list fails the run with no dump | Never act on a half-understood list; the failure is reported | Skip only the invalid line | Change the parsing loop | Orchestrator |
| 15 | 2026-12-03 | List syntax: four whitespace-separated fields, full-line `#` comments, restricted characters, no CRLF | Excludes paths, options and connection strings | Any PostgreSQL identifier | Edit the expressions | Orchestrator |
| 16 | 2026-12-03 | Leftover `.pending-*` files of a killed run are removed before the next dump | A SIGKILL cannot be trapped | Manual removal | Delete the line | Orchestrator |
| 17 | 2026-12-03 | `Happymeal-BE/.gitignore` un-ignores `deploy/backup/` (added to the scope) | Its `Backup*/` rule hides the new folder on Windows | Force-add every file | Remove the line | Orchestrator |
| 18 | 2026-12-03 | Retention also runs for a database whose dump failed in this run | The rule is not age based, so it cannot empty a folder | Skip it | Record failed names and skip them | Orchestrator |
| 19 | 2026-12-03 | A dump name with an impossible date stops that database's retention without deleting; folders of databases removed from the list are left untouched | Never delete on a selection that cannot be computed | Ignore the file, or clean every folder | Change the script | Orchestrator |
| 20 | 2026-12-03 | The backup service has a start time limit of 1 hour | A hung `pg_dump` would keep the deployment lock forever | No limit | Edit the service unit | Orchestrator |
| 21 | 2026-12-03 | The backup installer requires docker, flock, systemd and a running `happymeal-postgres`; each run of it enables and restarts the timer | Catch a wrong server before changing anything | Check only files | Edit the installer | Orchestrator |
| 22 | 2026-12-03 | Before the lock, the script waits for `pg_isready`, at most about 5 minutes for the whole list; an unready database is still tried | A catch-up run at boot must not fail only because PostgreSQL is starting | Systemd ordering only | Remove the wait loop | Orchestrator |
| 23 | 2026-12-03 | The upload goes to a fixed `rclone` remote configured in `/etc/happymeal/backup/rclone.conf`, and the script refuses a remote that is not of type `crypt` | A wrong configuration must never send readable data to Drive | Trust the configuration | Remove the check | Orchestrator |
| 24 | 2026-12-03 | Remote layout `happymeal-crypt:<database>`; copy never overwrites (`--ignore-existing`), and a differing copy blocks that database's remote retention | A damaged local file never replaces a good remote copy | Let copy overwrite | Remove the flag | Orchestrator |
| 25 | 2026-12-03 | Retention and upload run under a second lock (`backup-upload.lock`, 10 minutes) | Two runs must not upload twice or remove a file being uploaded | One lock for the whole run | Remove the lock | Orchestrator |
| 26 | 2026-12-03 | The upload is refused with readable names, `no_data_encryption`, missing secrets or example placeholders; `RCLONE_*` variables are unset | Never send readable data or use a public key | Check only the remote type | Remove the checks | Orchestrator |
| 27 | 2026-12-03 | Remote deletions go to the Drive trash (rclone default) | Least destructive; counts against the quota until emptied | `--drive-use-trash=false` | Add the flag | Orchestrator |
| 28 | 2026-12-03 | The service also waits for `network-online.target` | A catch-up run at boot must not fail for lack of network | Retry next day | Revert the unit lines | Orchestrator |
| 29 | 2026-12-03 | The ping address is a root-only file `/etc/happymeal/backup/ping-url`, never passed as a process argument | It is a secret | Put it in the unit | Change the script | Orchestrator |
| 30 | 2026-12-03 | A success ping needs a clean run to the end; the notice is bounded (about 34 s), sent after releasing the locks, and its failure does not change the result | A notification problem must not break backups, and a false success is the worst failure | Retry longer | Change `send_notice` | Orchestrator |
| 31 | 2026-12-03 | A run fails when local or Drive retention would remove the copy it has just made (wrong server clock) | Never report success without today's copy | Keep the file despite the rule | Remove the checks | Orchestrator |
| 32 | 2026-12-03 | Accepted theoretical limit: with two overlapping runs and later-dated copies only in Drive, one run can report success; the other and later runs fail | Needs a wrong clock and a manual overlapping run; the problem does not stay hidden | One more check | Add the check in `upload_database` | Orchestrator |
| 33 | 2026-12-03 | The operating guide `deploy/backups.md` is written in Spanish, like the deployment guide; the ADR in English | The owner follows the guide together with `deploy/README.md` | Guide in English | Translate it | Orchestrator |
| 34 | 2026-12-03 | The guide corrections found at installation go in a new pull request into the story branch, written by the orchestrator without a separate implementer or reviewer | Small documentation change from the owner's own report | Commit directly to the story branch, or a subagent round | Revert the commit | Orchestrator |
| 35 | 2026-12-03 | The checks that need time (first scheduled run, upload more than 7 days after authorizing, first quarterly check) move to Task 50, child of work item 49; the story can close before they are done. The restoration of step 6 is still done before closing | The owner wants to close the story now | Keep the story open until 2026-12-11; a User Story or a Bug | Close Task 50 into this story | User |

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 6 | The upload more than 7 days after authorizing is checked before closing the story | Checked later, in Task 50 | Owner decision (35) |
