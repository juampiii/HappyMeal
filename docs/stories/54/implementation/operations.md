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
| 1 | Report `docker compose version` of the server (pending doubt of the plan: `up --wait` with one-shot services) | Server | Owner | Before step 6, ideally before iac-3b | Version ≥ the one CI uses, or the fallback is applied |
| 2 | Bitwarden organization with Secrets Manager, project `happymeal-homelab`, read-only machine account for that project | Bitwarden | Owner | Before merge (step 6) | `bws secret list <project>` on the server with the token lists the names |
| 3 | Secrets in that project with the names of `runtime.env` today: `POSTGRES_PASSWORD`, `JWT_PRIVATE_KEY`, `GOOGLE_CLIENT_ID`, `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2`, `WEB_HOST`, `RABBITMQ_PASSWORD`, `MENUPLANNING_DB_PASSWORD` (list to be confirmed against the final Compose file) | Bitwarden | Owner | Before merge (step 6) | `docker compose config` with the downloaded file passes on the server |
| 4 | `GHCR_READ_TOKEN`: classic token of the owner, `read:packages` only, one year | GitHub → Bitwarden | Owner | Before merge (step 6) | Deployer pulls with it; renewal date noted |
| 5 | `GITHUB_DEPLOYMENTS_TOKEN`: fine-grained token, this repository only, *Deployments* read and write, one year | GitHub → Bitwarden | Owner | Before merge (step 6) | A deployment appears on `testing` |
| 6 | healthchecks.io check for deployments: period 5 min, grace 30 min; URL in `/etc/happymeal/deploy.conf` | healthchecks.io, server | Owner | Before merge (step 6) | Pings every 5 minutes |
| 7 | Install `bws` on the server; `git`, `curl` and Docker Compose present | Server | Owner | Before merge (step 6) | `install.sh` checks pass |
| 8 | Set the GitHub variable `HOMELAB_DEPLOY_ENABLED` to `false` before enabling the timer | GitHub | Owner | Before merge (step 6) | The old `deploy` job is skipped |
| 9 | Run `install.sh` from the story branch; write the machine account token file; enable `happymeal-deploy.timer` | Server | Owner | Before merge (step 6) | `happymeal-deploy status` and the journal show runs with nothing to deploy |
| 10 | Merge the final PR; follow the first pull deployment | GitHub, server | Owner / verify-release | Merge (step 7) | Commit deployed to `testing` with `success`; `/` 200, `/api/recipes` 401; both pre-migration dumps exist |
| 11 | Update the local `.workflow/project.json` to the deployment-status mode once the ai-tools verifier supports it | Owner's machine | Orchestrator | Before step 7 | `verify-release` follows the `testing` deployment |
| 12 | Remove the router forward to port 22 and the firewall drop-ins `20-public-ssh.conf` and `41-public-ssh.conf`; restart the firewall | Router, server | Owner | After merge (step 8) | From mobile data the former port does not answer; LAN login still works |
| 13 | Remove the `happymeal-deploy` account, its sudoers and sshd drop-ins, `/usr/local/sbin/happymeal-ssh-dispatch`, `/etc/happymeal/compose.testing.yml`, `/etc/happymeal/runtime.env`, and `/home/<user>/happymeal/.env` if unused | Server | Owner | After a successful pull deployment (step 8) | Files absent; a later merge still deploys |
| 14 | Delete `HOMELAB_SSH_KEY`, `HOMELAB_KNOWN_HOSTS`, `HOMELAB_HOST`, `HOMELAB_SSH_PORT`, `HOMELAB_DEPLOY_ENABLED` from GitHub | GitHub | Owner | After merge (step 8) | Not listed in the repository settings |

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
