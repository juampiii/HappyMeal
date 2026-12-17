# Happymeal-BE

Backend API for Happymeal. .NET 10, ASP.NET Core controllers, EF Core 10 on PostgreSQL.

## Configure

Run commands from `Happymeal-BE/`. Copy `.env.example` to `.env` (`Copy-Item .env.example .env` in PowerShell, `cp .env.example .env` in Bash), then set `POSTGRES_PASSWORD`, `RABBITMQ_PASSWORD`, `HAPPYMEAL_TAG` and the access settings below. `.env` is ignored by Git. Use separate passwords on the server.

## Messaging settings

`RABBITMQ_PASSWORD` is the password of the RabbitMQ user `happymeal`. Compose requires it, also in an existing `.env`. RabbitMQ creates the user only when its volume is empty, so changing the value later does not change the password.

`MENUPLANNING_DB_PASSWORD` is the password of the PostgreSQL user `menuplanning`, owner of the database `menuplanning` used by the menu service (`MenuPlanning`). Compose requires it, also in an existing `.env`; the default of `.env.example`, `menuplanning_local_dev`, matches `appsettings.Development.json`. Compose creates the user and the database if missing (service `menuplanning-db`), migrates them (`menuplanning-migrate`) and starts `menuplanning`, which answers `http://127.0.0.1:8093/health`.

Compose passes these settings to the API:

| Configuration key | Environment variable | Value in Compose |
|---|---|---|
| `Messaging:Host` | `Messaging__Host` | `rabbitmq` |
| `Messaging:Port` | `Messaging__Port` | Not set; defaults to `5672` |
| `Messaging:Username` | `Messaging__Username` | `happymeal` |
| `Messaging:Password` | `Messaging__Password` | `${RABBITMQ_PASSWORD}` |

Without `Messaging:Host` the API starts and answers as usual, and publications and hidings stay pending in the outbox.

## Access settings

The API requires sign-in with Google and only lets household members in. It does not start without these settings. In `.env` (Compose) they are variables, mapped to configuration keys:

| Variable | Configuration key | What it is |
|---|---|---|
| `JWT_PRIVATE_KEY` | `Authentication:Jwt:PrivateKey` | EC P-256 private key that signs the API's access tokens (ES256): PKCS#8 DER, base64, on one line. Generate it with the command below. |
| `GOOGLE_CLIENT_ID` | `Authentication:Google:ClientId` | OAuth client id of the Google web application. Google ID tokens must be issued for it. |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | `Household:Members:0`, `Household:Members:1` | Google account emails allowed to sign in. |

Generate the key in Bash (Git Bash on Windows) and put the output after `JWT_PRIVATE_KEY=` in `.env`:

```bash
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0
```

Outside the `Testing` environment the API also does not start when the value is not a P-256 private key. `JWT_SIGNING_KEY` is no longer read; an existing `.env` needs `JWT_PRIVATE_KEY`. For the testing server, the key is a Bitwarden secret: see [the deployment guide](deploy/README.md#rotating-a-secret) to replace it.

Never commit real values.

## Run with Docker Compose

Requires Docker with Compose; the SDK runs inside the build container.

```bash
docker compose up -d --build
```

Compose builds `happymeal-api`, `happymeal-migrate` and `happymeal-recognizer` (from `../Happymeal-Recognizer`). The API calls the recognizer at `http://recognizer:8080` and does not wait for it. PostgreSQL must become healthy, then the migration container applies the EF Core migrations and exits successfully before the API starts. This creates the schema on a new database without running the API in Development.

Compose also starts RabbitMQ (service `rabbitmq`, limited to 512 MB, data in a named volume). The API does not wait for it. Its ports are published on this machine only: 5672 for messaging and 15672 for the management panel, `http://127.0.0.1:15672` (user `happymeal`, password `RABBITMQ_PASSWORD`). On the testing server only the panel port is published, also on `127.0.0.1`.

- Health: `http://localhost:8080/health` (200, `Healthy`)
- `http://localhost:8080/api/recipes` returns 401 without a bearer token, so use `/health` as the smoke test.
- `/` returns 404; Scalar and OpenAPI are only available in Development.

## Observability stack (optional)

The `observability` profile adds four services that do not start by default: `otel-collector`, `tempo`, `loki` and `grafana` (configuration in `deploy/observability`). The services send traces and logs by OTLP to the Collector, which stores traces in Tempo and logs in Loki; Grafana reads both. Set `GRAFANA_ADMIN_PASSWORD` in `.env` first (the Grafana container refuses to start without it).

```bash
docker compose --profile observability up -d --build otel-collector tempo loki grafana
```

Grafana is at `http://127.0.0.1:3000` (user `admin`, password `GRAFANA_ADMIN_PASSWORD`). The Collector listens on `127.0.0.1:4318` for `dotnet run` and `cargo run` on this machine. Name the four services as above: `docker compose --profile observability up` without names also starts the whole application. Nothing in the application depends on the stack.

Nothing is exported unless you ask for it: `api`, `menuplanning` and `recognizer` get the `OTEL_*` variables, but an empty `OTEL_EXPORTER_OTLP_ENDPOINT` means no telemetry (the default, with or without the profile). To send traces and logs from the containers to the stack, set this in `.env` and recreate the three services (`docker compose up -d api menuplanning recognizer`):

```bash
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4318
```

`OTEL_TRACES_SAMPLER_ARG` (default `1.0`) is the share of the traces that are kept. For `dotnet run` or `cargo run` on this machine, set `OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:4318` in that shell instead.

## Run the API with the local SDK

Requires .NET SDK 10.0.400 or later and Docker. Start only PostgreSQL, the recognizer and RabbitMQ, and pass the password from `.env` in a local connection string; `dotnet run` does not load `.env`. Compose still reads the whole `.env`, so it must define `RABBITMQ_PASSWORD` and the access settings above even when only these services start; the API run with `dotnet run` takes its settings from environment variables, as shown below. In PowerShell:

```powershell
docker compose up -d --build postgres recognizer rabbitmq
$dbPassword = Read-Host 'POSTGRES_PASSWORD from .env'
$env:ConnectionStrings__Happymeal = "Host=localhost;Port=5432;Database=happymeal;Username=happymeal;Password=$dbPassword"
$env:Authentication__Jwt__PrivateKey = '<output of the key generation command>'
$env:Authentication__Google__ClientId = '<google-oauth-client-id>'
$env:Household__Members__0 = 'first.member@example.com'
$env:Household__Members__1 = 'second.member@example.com'
$env:Messaging__Host = 'localhost'
$env:Messaging__Username = 'happymeal'
$env:Messaging__Password = Read-Host 'RABBITMQ_PASSWORD from .env'
dotnet run --project RecipeBook/src/API
```

In Bash use `export Authentication__Jwt__PrivateKey=...` and the same names. The project has no user-secrets store; use environment variables as shown.

In Development the API applies migrations at startup. It reaches the recognizer at `http://localhost:8092`, which Compose publishes on this machine only. Without it, only ingredient recognition fails.

- Scalar UI: `https://localhost:7180/scalar/v1`
- OpenAPI: `https://localhost:7180/openapi/v1.json`
- Health: `https://localhost:7180/health`

## Deploy to the homelab

Every merge into `develop` is deployed to the `testing` environment without manual steps: CI publishes the images to GHCR and moves their `develop` tag, and a timer on the server deploys that commit with [`deploy/compose.testing.yml`](deploy/compose.testing.yml) and the secrets of a Bitwarden project. Installation, secrets, status, recovery and the rules the deployer applies to the Compose file are in the [deployment guide](deploy/README.md). The [build and deployment notes](docs/learning/02-docker-compose-build-and-deploy.md) explain the images and Compose behind it.

## Endpoints

| Method | Route | Result |
|--------|-------|--------|
| POST | `/api/auth/google` | 200 session, 400, 401, 403 |
| POST | `/api/auth/refresh` | 200 session, 400, 401, 403 |
| POST | `/api/auth/sign-out` | 204, 400 |
| GET | `/.well-known/openid-configuration` | 200 discovery document |
| GET | `/.well-known/jwks.json` | 200 public key set |
| GET | `/api/recipes` | 200 list, 401, 403 |
| GET | `/api/recipes/{id}` | 200, 401, 403, 404 |
| POST | `/api/recipes` | 201, 400, 401, 403 |
| PUT | `/api/recipes/{id}` | 200, 400, 401, 403, 404 |
| DELETE | `/api/recipes/{id}` | 204, 401, 403, 404 |
| POST | `/api/recipes/ingredients/recognition` | 200 recognized lines, 400, 401, 403, 503 |

`/api/auth/*`, `/health` and the two `/.well-known` key documents are anonymous. The key documents let other services check sessions; the public web address does not forward them to the API. Every `/api/recipes/**` call needs `Authorization: Bearer <accessToken>`: 401 means missing or invalid token, 403 means the account is not a household member. See [API error codes](docs/api-error-codes.md).

Recipes belong to the household: each recipe route only works on the recipes of the caller's household, a recipe of another household answers 404, and recipe names are unique within a household.

Ingredient recognition reads a free text, one ingredient per line, and stores nothing.
The API asks the recognizer service at `Recognizer:BaseUrl` (default
`http://recognizer:8080`; `http://localhost:8092` in Development). The setting is
optional: without a running recognizer only this endpoint fails, with 503. A blank value
means the default; a value that is not an absolute `http` or `https` address also answers 503.
See [ADR 0002](../docs/adr/0002-ingredient-recognizer.md).

Create, update, publish and hide raise `RecipeCreatedDomainEvent`,
`RecipeUpdatedDomainEvent`, `RecipePublishedDomainEvent` and `RecipeHiddenDomainEvent`.
`DELETE` hides the recipe and releases its name; it does not delete stored content.
These domain events are handled inside the transaction of the change; their handlers never
save. One of them adds the integration event that leaves the service: `recipe.published` when
a recipe is published and `recipe.hidden` when a published one is hidden. Drafts are never sent.
Only these events are stored in `Happymeal.OutboxMessages`, saved with the change and published
to RabbitMQ by a background dispatcher. See [ADR 0003](../docs/adr/0003-reliable-messaging.md) and the
[messaging guide](deploy/messaging.md) (Spanish).

## Tests

```bash
dotnet test --project RecipeBook/tests/Unit
dotnet test --project RecipeBook/tests/Integration
```

Integration tests start PostgreSQL and RabbitMQ containers, so Docker must be running.

## Structure

See the [architecture skill](skills/architecture/SKILL.md) for the full architecture guide.

## Agent skills

Start Claude Code or Codex in `Happymeal-BE/` to discover the [backend skills](skills/INDEX.md). Each tool loads a short entry that links to the shared skill.

See [SkillKit maintenance and verification](skills/MAINTENANCE.md) to add or update a skill.
