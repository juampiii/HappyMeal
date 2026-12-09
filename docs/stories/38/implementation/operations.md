# Operational requirements · 38 · Plan the weekly menu

What the change needs outside the code. No secret values are written here.

## How the repository deploys today

A push to `develop` runs `.github/workflows/testing.yml`: tests, image publication and a
deployment through a restricted SSH command that runs `/usr/local/sbin/happymeal-deploy` on
the homelab. The administrator installs the Compose file and the deployment scripts by hand
with `install.sh`; settings live in `/etc/happymeal/runtime.env`. The API `/health` check
decides that the deployment worked; `recognizer` and RabbitMQ are optional. One PostgreSQL
container holds the database `happymeal`. See `Happymeal-BE/deploy/README.md`.

## Requirements

| # | Requirement | Applies to | Who | When | How to check |
| --- | --- | --- | --- | --- | --- |
| 1 | New secret `MENUPLANNING_DB_PASSWORD` (password of the database user of `MenuPlanning`; only letters, digits and `. _ ~ + / = -`) in `/etc/happymeal/runtime.env` | Homelab | Administrator | Before merge into `develop` | The line exists once; `install.sh` passes |
| 2 | Reinstall `compose.testing.yml` and `happymeal-deploy` with `install.sh` from the story branch, after the role pull requests are merged into it (`install.sh` stops if `MENUPLANNING_DB_PASSWORD` is missing or empty) | Homelab | Administrator | Before merge into `develop` | `install.sh` ends with `Installed.` |
| 3 | New database and user for `MenuPlanning` inside the existing PostgreSQL container, created by the deployment and safe to repeat | Database | CI (deployment) | On merge | The deployment log says it created or found them |
| 4 | Migrations of the `MenuPlanning` database (its own migration image): `InitialCreate` (empty), `AddRecipeCopyAndInbox` (tables `Recipes` and `InboxMessages`) and `AddWeeklyMenus` (tables `WeeklyMenus`, `Meals` and `PlannedRecipes`), all in schema `MenuPlanning`; no data of the recipe book changes | Database | CI (deployment) | On merge | `menuplanning` healthy; the migration is listed in its history table |
| 5 | New containers `menuplanning` (and its `migrate` image) running and healthy; optional: a failure does not stop the API or the web | Homelab | CI (deployment) | After merge | `docker compose ps` on the server |
| 6 | The server can pull the new images of `MenuPlanning`. New GHCR packages are private by default and the server pulls without logging in, so the first deployment would report `menuplanning image could not be pulled` until the owner makes both packages (`happymeal-menuplanning` and `happymeal-menuplanning-migrate`) Public after the first publish run, checks an anonymous `docker manifest inspect ghcr.io/juampiii/happymeal-menuplanning:sha-<sha>`, and reruns the deployment (see requirement 14) | Homelab | CI (deployment) and owner (package visibility) | On merge | Container running |
| 7 | The `web` image has the route `/api/menus*` to `menuplanning`; the recipe book keeps working with the service stopped (`502` only on `/api/menus*`) | Homelab | CI (deployment) | On merge | `/` answers `200` and `/api/menus/recipes` answers `401` |
| 8 | The queues `menuplanning.recipe-published` and `menuplanning.recipe-hidden` (with their `.failed` queues) are created when `menuplanning` starts for the first time. After that, run `resend-recipes` so it receives the already published recipes (its queues are born at its first start) | Homelab | User | After the first start | `GET /api/menus/recipes` lists the published recipes |
| 9 | Add the line `menuplanning happymeal-postgres menuplanning menuplanning` to `/etc/happymeal/backup/databases.conf` by hand: `install.sh` does not install that file and the backup installer never replaces an installed list, so forgetting it leaves the database without backups. Do it right after the first successful `menuplanning` deployment: the database does not exist before, and the scheduled backup would wait up to 5 minutes for it and end failed with a failure notice | Homelab | Administrator | After the first successful `menuplanning` deployment | The next backup contains a dump of `menuplanning` |
| 10 | Every local `Happymeal-BE/.env` needs `MENUPLANNING_DB_PASSWORD`, or `docker compose` fails | Developer machines | User | After pulling the change | `docker compose config --quiet` |
| 11 | Sessions issued before the deployment lack the claim `household_size` for up to 15 minutes; `/api/menus*` answers `401` to them and the frontend refreshes and retries once | Users | User | After merge | A session from before the deployment still reaches the menu after one refresh |
| 12 | `MenuPlanning` container settings: `ConnectionStrings__MenuPlanning` (database and user `menuplanning`, password from `MENUPLANNING_DB_PASSWORD`) `Authentication__ApiAddress=http://api:8080` and, for RabbitMQ, `Messaging__Host=rabbitmq`, `Messaging__Username=happymeal`, `Messaging__Password` (taken from the existing `RABBITMQ_PASSWORD`, no new secret; without the broker the service still starts and answers `/health`); the service refuses to start without a valid address. The user `menuplanning` must own its database | Homelab | CI (deployment), through the Compose file | On merge | `docker compose config` on the server shows both; the service starts |
| 13 | The service publishes `127.0.0.1:8093` on the server (loopback, for the deployment health check); the port must be free. Its migration log is `menuplanning-migration.log` in the deployment state folder. Failure messages: `menuplanning image could not be pulled`, `database could not be created`, `migration failed`, `failed to start`, `did not become healthy` | Homelab | Administrator | Before merge into `develop` | `ss -ltn` shows nothing on 8093 |
| 14 | Make the two new GHCR packages Public after the first publish run, check them anonymously and rerun the deployment (see requirement 6) | GitHub | Owner | After the first publish run of the merge | `docker manifest inspect ghcr.io/juampiii/happymeal-menuplanning:sha-<sha>` works without logging in |
| 15 | Optional setting `MenuPlanning__TimeZone` (default `Europe/Madrid`, also in `appsettings.json`); an unknown zone id stops the service at startup. The Compose files do not set it | Homelab | Administrator | Only to change the zone | The week changes on the midnight of that zone |

## Impact on the current deployment

| Behavior that changes | Effect on the existing deployment | Mitigation |
| --- | --- | --- |
| The new Compose file requires `MENUPLANNING_DB_PASSWORD` | `install.sh` stops without replacing anything when it is missing | Requirement 1 first |
| Merge without reinstalling | The API and the web deploy as before; the menu service is not started and `/api/menus*` answers `502` | Reinstall and rerun the deployment |
| `menuplanning` fails to start or to migrate | The API and the web stay deployed; the deployment job reports the failure. A missing `MENUPLANNING_DB_PASSWORD` aborts the whole deployment before anything is stopped, so `install.sh` checks it | Check the container logs and rerun the same commit |
| The proxy gains a route | The recipe book must not depend on it | Tested in step 3 with the service stopped |

## Recovery

A `menuplanning` failure does not block the API, the web or later deployments. Failures of
the API and its migration keep the procedure in `Happymeal-BE/deploy/README.md`. The guide to
operate `MenuPlanning` is written in step 7.
