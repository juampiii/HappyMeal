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

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
