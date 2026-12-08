# Operational requirements · 48 · Reliable messaging over RabbitMQ

## How the repository deploys today

A push to `develop` runs `.github/workflows/testing.yml`: tests, image publication and
deployment through a restricted SSH command that runs `/usr/local/sbin/happymeal-deploy`
on the homelab. The administrator installs the Compose file and the deployment scripts by
hand with `install.sh`; settings live in `/etc/happymeal/runtime.env`. The API `/health`
check decides that the deployment worked. See `Happymeal-BE/deploy/README.md`.

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | New secret `RABBITMQ_PASSWORD` (password of the broker user `happymeal`) in `/etc/happymeal/runtime.env` | Homelab | Administrator | Before merge into `develop` | The line exists once; `install.sh` passes |
| 2 | Port 15672 free on the server | Homelab | Administrator | Before merge into `develop` | `ss -ltn` shows nothing on 15672 |
| 3 | Reinstall `compose.testing.yml` and `happymeal-deploy` with `install.sh` from the story branch, after the role pull requests are merged into it. The new Compose file passes `Messaging__Host`, `Messaging__Username` and `Messaging__Password` to the API | Homelab | Administrator | Before merge into `develop` | `install.sh` ends with `Installed.` |
| 4 | Migration that adds the recipe change counter; keeps all data | Database | CI (deployment) | On merge | Deployment healthy, recipes intact |
| 4b | Migration `StoreIntegrationEventsInOutbox`: adds the schema version column and closes pending domain event rows, which are never published. There is no real data yet; `resend-recipes` gives a consumer every published recipe | Database | CI (deployment) | On merge | Deployment healthy; closed rows show a reason in `Error` |
| 5 | `rabbitmq` container running and healthy, with its volume | Homelab | CI (deployment) | After merge | `docker compose ps` on the server |
| 6 | Panel reachable only through an SSH tunnel; no new port from the internet | Homelab | User | After merge | Tunnel opens the panel; ports 5672 and 15672 do not answer from outside |
| 7 | The server can pull `rabbitmq:4.4.1-management-alpine` from Docker Hub | Homelab | CI (deployment) | On merge | Container running |
| 8 | New volume `happymeal_happymeal-rabbitmq-data`, not backed up (plan decision) | Homelab | CI (deployment) | On merge | `docker volume ls` |
| 9 | Every local `Happymeal-BE/.env` needs `RABBITMQ_PASSWORD`, or `docker compose` fails | Developer machines | User | After pulling the change | `docker compose config --quiet` |
| 10 | The API reaches the broker: without the `Messaging` settings `/health` still passes and messages only wait | Homelab | User | After merge | After publishing a recipe, its row in `Happymeal.OutboxMessages` gets `ProcessedOn` and no `Error` |

The password is only applied to an empty volume: changing it later in `runtime.env` does
not change the broker password.

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The new Compose file requires `RABBITMQ_PASSWORD` | `install.sh` stops without replacing anything when it is missing | Requirement 1 first |
| Merge without reinstalling | The API deploys as before, without a broker; publications and hidings wait in the outbox | Reinstall and rerun the deployment |
| RabbitMQ does not start | The API stays deployed; the deployment job reports the failure | Check the container logs and rerun the same commit |

## Recovery

A RabbitMQ failure does not block the API or later deployments. API and migration
failures keep the current recovery procedure in `Happymeal-BE/deploy/README.md`.
