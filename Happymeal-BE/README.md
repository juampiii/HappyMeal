# Happymeal-BE

Backend API for Happymeal. .NET 10, ASP.NET Core controllers, EF Core 10 on PostgreSQL.

## Configure

Run commands from `Happymeal-BE/`. Copy `.env.example` to `.env` (`Copy-Item .env.example .env` in PowerShell, `cp .env.example .env` in Bash), then set `POSTGRES_PASSWORD`, `HAPPYMEAL_TAG` and the access settings below. `.env` is ignored by Git. Use a separate password on the server.

## Access settings

The API requires sign-in with Google and only lets household members in. It does not start without these settings. In `.env` (Compose) they are variables, mapped to configuration keys:

| Variable | Configuration key | What it is |
|---|---|---|
| `JWT_SIGNING_KEY` | `Authentication:Jwt:SigningKey` | Random secret of at least 32 bytes that signs the API's access tokens. Generate one with `openssl rand -base64 48`. |
| `GOOGLE_CLIENT_ID` | `Authentication:Google:ClientId` | OAuth client id of the Google web application. Google ID tokens must be issued for it. |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | `Household:Members:0`, `Household:Members:1` | Google account emails allowed to sign in. |

Never commit real values.

## Run with Docker Compose

Requires Docker with Compose; the SDK runs inside the build container.

```bash
docker compose up -d --build
```

Compose builds `happymeal-api` and `happymeal-migrate`. PostgreSQL must become healthy, then the migration container applies the EF Core migrations and exits successfully before the API starts. This creates the schema on a new database without running the API in Development.

- Health: `http://localhost:8080/health` (200, `Healthy`)
- `http://localhost:8080/api/recipes` returns 401 without a bearer token, so use `/health` as the smoke test.
- `/` returns 404; Scalar and OpenAPI are only available in Development.

## Run the API with the local SDK

Requires .NET SDK 10.0.400 or later and Docker. Start only PostgreSQL and pass the password from `.env` in a local connection string; `dotnet run` does not load `.env`. Compose still reads the whole `.env`, so it must define the access settings above even when only PostgreSQL starts; the API run with `dotnet run` takes its settings from environment variables, as shown below. In PowerShell:

```powershell
docker compose up -d postgres
$dbPassword = Read-Host 'POSTGRES_PASSWORD from .env'
$env:ConnectionStrings__Happymeal = "Host=localhost;Port=5432;Database=happymeal;Username=happymeal;Password=$dbPassword"
$env:Authentication__Jwt__SigningKey = '<random secret of at least 32 bytes>'
$env:Authentication__Google__ClientId = '<google-oauth-client-id>'
$env:Household__Members__0 = 'first.member@example.com'
$env:Household__Members__1 = 'second.member@example.com'
dotnet run --project src/Happymeal.API
```

In Bash use `export Authentication__Jwt__SigningKey=...` and the same names. The project has no user-secrets store; use environment variables as shown.

In Development the API applies migrations at startup.

- Scalar UI: `https://localhost:7180/scalar/v1`
- OpenAPI: `https://localhost:7180/openapi/v1.json`
- Health: `https://localhost:7180/health`

## Deploy to the homelab

For automated deployment from `develop` to `testing` using GitHub Actions and
GHCR, follow the [setup guide](deploy/README.md). The manual procedure below
remains available; do not run it concurrently with automated deployment.

Build both images with `./build.ps1` from PowerShell. It appends the Git short SHA to the version in `.env` and sets `$env:HAPPYMEAL_TAG` for that shell. Transfer both `happymeal-api:<tag>` and `happymeal-migrate:<tag>` to the server. Put `docker-compose.prod.yml` and a server-specific `.env` in the deployment folder, with `HAPPYMEAL_TAG` set to that exact tag, then run:

```bash
docker compose -f docker-compose.prod.yml up -d
docker compose -f docker-compose.prod.yml ps -a
docker compose -f docker-compose.prod.yml logs --tail 50 migrate api
curl --fail-with-body http://127.0.0.1:8091/health   # run on the server; see deploy/README.md for the web checks
```

The server `.env` must also define `JWT_SIGNING_KEY`, `GOOGLE_CLIENT_ID`, `HOUSEHOLD_MEMBER_1` and `HOUSEHOLD_MEMBER_2` (see [Access settings](#access-settings)); Compose refuses to start without them. The production file uses prebuilt images, publishes the API on port 8091 and keeps PostgreSQL on the internal network. A successful `migrate` container exits with code 0. Keep the deployment folder (Compose project name) unchanged to reuse the database volume.

See the [build and deployment guide](docs/learning/02-docker-compose-build-and-deploy.md#deploy-by-hand-to-the-debian-server) for image transfer, backups, migration checks and rollback.

## Endpoints

| Method | Route | Result |
|--------|-------|--------|
| POST | `/api/auth/google` | 200 session, 400, 401, 403 |
| POST | `/api/auth/refresh` | 200 session, 400, 401, 403 |
| POST | `/api/auth/sign-out` | 204, 400 |
| GET | `/api/recipes` | 200 list, 401, 403 |
| GET | `/api/recipes/{id}` | 200, 401, 403, 404 |
| POST | `/api/recipes` | 201, 400, 401, 403 |
| PUT | `/api/recipes/{id}` | 200, 400, 401, 403, 404 |
| DELETE | `/api/recipes/{id}` | 204, 401, 403, 404 |

`/api/auth/*` and `/health` are anonymous. Every `/api/recipes/**` call needs `Authorization: Bearer <accessToken>`: 401 means missing or invalid token, 403 means the account is not a household member. See [API error codes](docs/api-error-codes.md).

Create, update, publish and hide raise `RecipeCreatedDomainEvent`,
`RecipeUpdatedDomainEvent`, `RecipePublishedDomainEvent` and `RecipeHiddenDomainEvent`.
`DELETE` hides the recipe and releases its name; it does not delete stored content.
Events are stored in `Happymeal.OutboxMessages` in the same transaction and delivered
by a background dispatcher.

## Tests

```bash
dotnet test --project tests/Happymeal.UnitTests
dotnet test --project tests/Happymeal.IntegrationTests
```

Integration tests start a PostgreSQL container, so Docker must be running.

## Structure

See the [architecture skill](skills/architecture/SKILL.md) for the full architecture guide.

## Agent skills

Start Claude Code or Codex in `Happymeal-BE/` to discover the [backend skills](skills/INDEX.md). Each tool loads a short entry that links to the shared skill.

See [SkillKit maintenance and verification](skills/MAINTENANCE.md) to add or update a skill.
