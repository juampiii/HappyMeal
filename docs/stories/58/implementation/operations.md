# Operational requirements · 58 · Trace a published recipe across services with OpenTelemetry

What the change needs outside the code. Complete it during intake and check it against
the diff in the full-branch review. Never write secret values: name the secret and its
purpose only.

## How the repository deploys today

Every merge into `develop` reaches the `testing` environment in the homelab by itself: GitHub Actions
tests it, publishes six images tagged `sha-<commit>` and moves their `develop` tag. A root-installed
deployer on the server checks the tag every 5 minutes, reads the secrets of the Bitwarden project
`happymeal-homelab`, validates `compose.testing.yml` against its rules and runs `docker compose up --wait`
with project name `happymeal`. A deployment is good only if every service with a health check becomes
healthy. Nothing is installed by hand on the server per feature. See
[deploy/README.md](../../../../Happymeal-BE/deploy/README.md).

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | Secret `GRAFANA_ADMIN_PASSWORD` (administrator password of Grafana) in the Bitwarden project `happymeal-homelab` | Server, deployer | User | Before merge into `develop` | `verify-release` before-merge walk; after merge, the first deployment renders the Compose file and `happymeal-deploy status` shows the merge commit |
| 2 | Four new images published by CI: `happymeal-otel-collector`, `-tempo`, `-loki`, `-grafana` (tag `sha-<commit>`, then `develop`) | GHCR | CI | After merge | `docker manifest inspect ghcr.io/juampiii/happymeal-<name>:develop`; the token `GHCR_READ_TOKEN` must be allowed to read them |
| 3 | Four new services in `compose.testing.yml` with named volumes `happymeal-tempo-data`, `-loki-data`, `-grafana-data`, health checks that count in `up --wait`, memory limits (128 + 384 + 384 + 512 MB, about 1.4 GB; Grafana 13.3.3 measured 440 MiB at start-up, so 512 MB is provisional until the owner confirms) and no published port except Grafana on `127.0.0.1:3300` | Server | Deployer | After merge | `docker ps` on the server shows the four healthy; `ss -ltn` shows `3300` only on loopback |
| 4 | Variables `OTEL_*` for `api`, `menuplanning` and `recognizer` (see `contract.md`) | Server | Deployer | After merge | `docker inspect` of each container shows them |
| 5 | Migration adds the optional column `TraceParent` to `OutboxMessages` of the recipe book database | PostgreSQL `happymeal` | `migrate` container | After merge, before the API starts | `migrate` exits 0; the running API keeps working because the column is optional; old rows have no value |
| 6 | Open Grafana through an SSH tunnel to `127.0.0.1:3300`, user `admin` and the secret of row 1 | Owner's computer | User | After merge | `http://127.0.0.1:3300/api/health` through the tunnel answers `ok` |
| 7 | Memory of the recognizer under the OpenTelemetry SDK (limit 64 MB). Measured in rec-2: peak 5 to 11 MiB after up to 4,000 requests, with and without a collector; the limit stays | Server and local Compose | `rec` | Done before merge | `docker stats` of the recognizer on `testing` after the first deployment (step 6) |
| 8 | Optional secret `OTEL_TRACES_SAMPLER_ARG` (for example `0.25`) in the Bitwarden project to lower the share of traces kept; without it the value is 1.0 | Server, deployer | User | Only when the owner wants to lower sampling | `docker inspect` of `api` shows the value |
| 9 | Local profile on the owner computer: `GRAFANA_ADMIN_PASSWORD` in the git-ignored `Happymeal-BE/.env` (any value; Grafana refuses to start without it), `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4318` in the same file to see traces (empty by default, so nothing is exported), optional `OTEL_TRACES_SAMPLER_ARG`, and ports `127.0.0.1:3000` and `127.0.0.1:4318` free | Owner computer | User | Only to try the profile before or after the merge | `docker compose --profile observability up -d --build otel-collector tempo loki grafana` leaves four healthy; Grafana on `http://127.0.0.1:3000` |
| 10 | Retention: 7 days of traces and 14 of logs; data in named volumes without backup | Server | Deployer | After merge | Grafana shows data older than a few days only up to those limits |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| `GRAFANA_ADMIN_PASSWORD` becomes required | If it is missing the deployer fails while rendering the Compose file, before stopping anything; the version is not deployed and the check repeats | Create it in Bitwarden before merging (row 1) |
| A CI failure building one of the four new images | The `develop` tag does not move; nothing deploys | Fix the image; the next commit publishes everything |
| One of the new services does not become healthy | `up --wait` fails: the deployment is reported as failed, though API, `MenuPlanning` and the recognizer start (nothing depends on the stack) | A newer commit deploys normally; recovery in the deployment guide |
| New column in the outbox table | None: optional, applied before the API starts | Rows already there are published without a trace |
| Four more containers (about 1.4 GB; Grafana 512 MB is provisional until the owner confirms) | Memory use of the 8 GB server grows | Limits and health checks of row 3 |

## Recovery

A failed deployment leaves the previous version running and the check repeating every 5 minutes; a newer
commit that fixes it deploys by itself. The deployer rules and the recovery steps are in
[deploy/README.md](../../../../Happymeal-BE/deploy/README.md); do not copy them here. The administrator
unblocks a refused Compose file by merging a corrected one. Nothing in this story needs manual cleanup
of volumes, because the observability data is disposable.
