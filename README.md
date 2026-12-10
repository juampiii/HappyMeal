# HappyMeal

Recipe book and weekly menu planner for a household of two. Personal project, built to practise
a production-style stack end to end: API, web app, messaging, containers and automated deployment.

> Status: runs on a self-hosted **testing** environment. Only the household members can sign in.
> There is no production environment yet.

## What it does

- Stores recipes, with ingredients entered as free text. A small Rust service turns lines such as
  "200 g de harina" into structured ingredients, units and remarks.
- Plans the weekly menu from the published recipes.
- Keeps the two backend services in sync with messaging: the recipe service publishes recipe
  changes (published, hidden) to RabbitMQ through a transactional outbox; the menu service receives
  `recipe.published` and `recipe.hidden` and keeps its own copy, using an inbox so that a repeated
  message has no second effect.
- Signs users in with Google and only lets the household members in.
- Spanish and English interface.

## Repository layout

| Folder | What it is |
| --- | --- |
| [Happymeal-BE](Happymeal-BE) | .NET 10 backend, two services with their own PostgreSQL database: `RecipeBook` (recipes, recognition, sign-in) and `MenuPlanning` (weekly menu). `Shared` holds the contracts, the outbox and inbox messaging library and the test fixtures. Unit and integration tests. |
| [Happymeal-FE](Happymeal-FE) | Angular web app, served by Caddy. Unit and Playwright end-to-end tests. |
| [Happymeal-Recognizer](Happymeal-Recognizer) | Ingredient recognition service in Rust. |
| [docs](docs) | Architecture decision records (`adr/`) and one folder per delivered story (`stories/`). |

## Decisions worth reading

- [0003 · Reliable messaging](docs/adr/0003-reliable-messaging.md): outbox and at-least-once delivery with RabbitMQ.
- [0002 · Ingredient recognizer](docs/adr/0002-ingredient-recognizer.md)
- [0001 · Database backups](docs/adr/0001-database-backups.md)

## Run it

Needs Docker with Compose and your own Google OAuth client, because sign-in is required. Copy
`.env.example` to `.env`, fill in the settings listed in [Happymeal-BE/README.md](Happymeal-BE/README.md)
(database and RabbitMQ passwords, JWT key, Google client id, household emails), then:

```powershell
cd Happymeal-BE
cp .env.example .env
docker compose up -d --build
```

Each API answers `/health`. Tests, from `Happymeal-BE`:

```powershell
dotnet test --project RecipeBook/tests/Unit
dotnet test --project RecipeBook/tests/Integration
dotnet test --project MenuPlanning/tests/Unit
dotnet test --project MenuPlanning/tests/Integration
```

The integration tests start PostgreSQL and RabbitMQ containers, so Docker must be running. In
`Happymeal-FE`: `npm test -- --watch=false` and `npm run test:e2e`. In `Happymeal-Recognizer`:
`cargo test`.

## Delivery

A merged pull request into `develop` runs CI (build, tests, container images in GHCR). A timer on
the homelab server then deploys that commit to the testing environment by itself, and GitHub shows
the result. See [the deployment guide](Happymeal-BE/deploy/README.md).

## How it is built

Work is split into stories (refine, plan, implement, review, close) with Claude Code skills and
subagents from [ai-tools](https://github.com/juampiii/ai-tools), keeping a human decision at each
gate. Every story leaves its plan and outcome in [docs/stories](docs/stories).
