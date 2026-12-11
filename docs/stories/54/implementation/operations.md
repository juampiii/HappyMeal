# Operational requirements · 54 · Simplify the homelab deployment pipeline

What the change needs outside the code. Complete it during intake and check it against
the diff in the full-branch review. Never write secret values: name the secret and its
purpose only.

## How the repository deploys today

Every push to `develop` that is not documentation only runs `.github/workflows/testing.yml`:
`test`, then `publish` (six images `sha-<commit>` in GHCR), then `deploy`, which connects over
public SSH as `happymeal-deploy` and runs the root-installed `/usr/local/sbin/happymeal-deploy`
with `/etc/happymeal/compose.testing.yml` and `/etc/happymeal/runtime.env`, both installed and
edited by hand. The deployment is judged healthy by the API `/health` on `127.0.0.1:8091` and
per-service health waits; a failure after migrating leaves `needs-recovery`. See
`Happymeal-BE/deploy/README.md`.

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | Docker Compose on the server supports `up --wait` with one-shot services (pending doubt of the plan) | Server | Owner | Resolved 2026-12-10 | Server reports Compose v5.6.0: supported, no fallback needed |
| 2 | Bitwarden organization with Secrets Manager, project `happymeal-homelab`, read-only machine account for that project | Bitwarden | Owner | Before merge (step 6) | `bws secret list <project>` on the server with the token lists the names |
| 3 | Secrets in that project with the names of `runtime.env` today: `POSTGRES_PASSWORD`, `JWT_PRIVATE_KEY`, `GOOGLE_CLIENT_ID`, `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2`, `WEB_HOST`, `RABBITMQ_PASSWORD`, `MENUPLANNING_DB_PASSWORD` | Bitwarden | Owner | Before merge (step 6) | `docker compose config` with the downloaded file passes on the server |
| 4 | `GHCR_READ_TOKEN`: classic token of the owner, `read:packages` only, one year | GitHub → Bitwarden | Owner | Before merge (step 6) | Deployer pulls with it; renewal date noted |
| 5 | `GITHUB_DEPLOYMENTS_TOKEN`: fine-grained token, this repository only, *Deployments* read and write, one year | GitHub → Bitwarden | Owner | Before merge (step 6) | A deployment appears on `testing` |
| 6 | healthchecks.io check for deployments: period 5 min, grace 30 min; URL in `/etc/happymeal/deploy.conf` | healthchecks.io, server | Owner | Before merge (step 6) | Pings every 5 minutes |
| 7 | Install `bws` on the server; `git`, `curl`, `jq`, `flock`, `timeout` and Docker Compose (with `config --no-env-resolution`) present | Server | Owner | Before merge (step 6) | `install.sh` checks pass |
| 7a | `/etc/happymeal/deploy.conf`, owner root, mode 600, data only (never sourced): `BWS_PROJECT_ID=<project UUID>`, optionally `BWS_SERVER_URL=<https://vault.bitwarden.eu or https://vault.bitwarden.com>` (default: bitwarden.com), and `HEALTHCHECKS_URL=<https ping URL, no trailing slash or query>` | Server | Owner | Before merge (step 6) | `happymeal-deploy` refuses other keys, modes or owners |
| 7b | `/etc/happymeal/bws-token`, owner root, mode 600, the machine account access token on one line | Server | Owner | Before merge (step 6) | Same check as 7a |
| 7c | Bitwarden values: unique names, none starting with `COMPOSE_`, one line each, no double quote, `$`, backslash or line break in a value; `GHCR_READ_TOKEN` is required | Bitwarden | Owner | Before merge (step 6) | A malformed download stops the run before the registry |
| 7d | The deployer uses `/run/happymeal-deploy` (700, emptied after every run), `/var/lib/happymeal-deploy/state` (700, lock shared with `happymeal-backup`, files `deployed` and `failed` with `COMMIT FINGERPRINT`) and `/var/lib/happymeal-deploy/checkout` (700, recreated on each preparation) | Server | Deployer | — | `happymeal-deploy status` (iac-3b) |
| 7e | The deployment Compose file must stay printable ASCII and contain no `include` or `extends` (comments too), no `!` (YAML tags such as `!reset`), no `\x`/`\u`/`\U` escapes and no line ending in a backslash; no external or `host` network, no device reservation. Otherwise the deployer refuses the commit (reason in the journal and the healthchecks.io failure ping; no GitHub deployment is created, because refusals happen before stopping) until the root-installed script is changed | Repository | Developers | Every merge | The refusal reason in the journal and the healthchecks.io failure ping |
| 7f | Pre-migration copies: `/var/backups/happymeal/<UTC timestamp>-<commit>/` with `happymeal.dump` and `menuplanning.dump` (last three kept, rotated only after a successful deployment); copies of failed deployments in `/var/backups/happymeal/failed/`, never deleted automatically: root removes them by hand when no longer needed | Server | Deployer / Owner | Every deployment | `happymeal-deploy status` lists them |
| 7g | State: `state/deployed`, `state/failed` (`COMMIT FINGERPRINT`) and `state/deployment.log` (root 600, redacted Compose diagnostics of the last deployment) | Server | Deployer | Every deployment | `happymeal-deploy status`; read the log as root |
| 7h | If the `postgres` data volume exists, `postgres` must be running when a deployment starts; otherwise the run fails before stopping anything and is retried | Server | Deployer | Every deployment | Journal reason |
| 8 | Set the GitHub variable `HOMELAB_DEPLOY_ENABLED` to `false` before running `install.sh` (it replaces the script the old SSH job calls) | GitHub | Owner | Before merge (step 6) | The old `deploy` job is skipped |
| 9 | As root from a checkout of the story branch, `bash Happymeal-BE/deploy/install.sh`: it checks the tools, asks for `BWS_PROJECT_ID`, then `HEALTHCHECKS_URL` and the machine account token without echo, writes `deploy.conf` and `bws-token` (root 600), installs the script and the units and only runs `daemon-reload`. Then run `happymeal-deploy` once by hand and `systemctl enable --now happymeal-deploy.timer` | Server | Owner | Before merge (step 6), after row 8 | Until the merge publishes `:develop`, the manual run ends at "cannot pull …:develop" (row 9b); afterwards `happymeal-deploy status` and the journal show runs with nothing to deploy |
| 9b | Until the merge publishes `ghcr.io/juampiii/happymeal-api:develop` (today's `develop` workflow does not tag it), every run stops before stopping anything with "cannot pull …:develop" and pings failure. The manual run at step 6 is expected to end there (it has already proved Bitwarden, the token and the registry login). Enable the timer just before merging, or accept failure pings until then | Server | Owner | Step 6 to step 7 | `journalctl -u happymeal-deploy` shows the pull message and nothing else changed |
| 9c | The Bitwarden organisation may be on the bitwarden.com or the EU cloud: the deployer runs `bws` with an empty `HOME` and its `BWS_*` settings cleared, and passes `--server-url` only from `BWS_SERVER_URL` in `deploy.conf` (EU: `https://vault.bitwarden.eu`, set by `install.sh`) | Bitwarden | Owner | Before step 6 | `bws --server-url <cloud> secret list` works from the server with the token |
| 9a | The service ends a hung run after 90 minutes (`TimeoutStartSec`); on stop, the script has 5 minutes to restart the writers | Server | systemd | — | `systemctl status happymeal-deploy.service` |
| 10 | Merge the final PR; follow the first pull deployment | GitHub, server | Owner / verify-release | Merge (step 7) | Commit deployed to `testing` with `success`; `/` 200, `/api/recipes` 401; both pre-migration dumps exist |
| 11 | Update the local `.workflow/project.json` to the deployment-status mode once the ai-tools verifier supports it | Owner's machine | Orchestrator | Before step 7 | `verify-release` follows the `testing` deployment |
| 12 | Remove the router forward to port 22 and the firewall drop-ins `20-public-ssh.conf` and `41-public-ssh.conf`; restart the firewall | Router, server | Owner | After merge (step 8) | From mobile data the former port does not answer; LAN login still works |
| 13a | Remove the SSH-era dumps `/var/backups/happymeal/*.dump` (flat files, not part of the new rotation) once a pull deployment has made its own copy, and the old state files `current`, `latest-run`, `needs-recovery` and the migration logs under `/var/lib/happymeal-deploy/state` | Server | Owner | After merge (step 8) | `ls` shows only the new copies and state files |
| 13 | Remove the `happymeal-deploy` account (`userdel` without `-r`: its home `/var/lib/happymeal-deploy` holds the new deployer's state), its sudoers and sshd drop-ins, `/usr/local/sbin/happymeal-ssh-dispatch`, `/etc/happymeal/compose.testing.yml`, `/etc/happymeal/runtime.env`, and `/home/<user>/happymeal/.env` if unused | Server | Owner | After a successful pull deployment (step 8) | Files absent; a later merge still deploys |
| 14 | Delete `HOMELAB_SSH_KEY`, `HOMELAB_KNOWN_HOSTS`, `HOMELAB_HOST`, `HOMELAB_SSH_PORT`, `HOMELAB_DEPLOY_ENABLED` from GitHub | GitHub | Owner | After merge (step 8) | Not listed in the repository settings |
| 15 | Keep the GitHub environment `testing` (no workflow uses it any more, but the pull deployer reports its deployments there). Its protection rules, if any, do not apply to deployments created through the API; only its secrets go (row 14) | GitHub | Owner | After merge (step 8) | The environment still lists the latest deployment |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The final PR removes the SSH `deploy` job | No deployment from Actions after the merge | The pull deployer is installed and running before the merge (step 6); the merge is its first deployment |
| Installing the new `/usr/local/sbin/happymeal-deploy` replaces the script the SSH dispatch calls | An old-style SSH deployment would fail | `HOMELAB_DEPLOY_ENABLED=false` before installing (requirement 8) |
| The first pull deployment recreates every container from the commit's Compose file | API briefly down, as in every deployment | Same project and volume names, so data, certificates and RabbitMQ state are kept; dumps of both databases before migrating |
| Every service must become healthy (`up --wait`); no optional services | A broken recognizer, RabbitMQ or menu service now fails the deployment | Failed pair is marked and not retried; fix forward or `happymeal-deploy retry` |
| `runtime.env` is no longer read | — | Kept on the server until step 8 as a fallback |
| Scheduled backups (#49) | Unchanged: same lock, `/var/backups/happymeal/scheduled/` untouched | — |

## Recovery

A failure before anything is stopped (Bitwarden, registry, Compose checks, pull) changes nothing
and is retried at the next timer run. A failure after the API is stopped marks the pair commit
and secrets fingerprint as failed, keeps its pre-migration copy outside the three-copy rotation,
and does not block a newer commit or changed secret. The owner can run `happymeal-deploy retry`
from the home network. The guide (`Happymeal-BE/deploy/README.md`, rewritten in iac-6) holds the
exact steps, including restoring a pre-migration copy.
