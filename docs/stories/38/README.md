# 38 · Plan the weekly menu

**Story:** [Azure DevOps #38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) · refined story: [story.en.md](story.en.md)
**Plan date:** 2026-12-09
**Plan status:** Agreed (2026-12-09)
**Story status:** Closed (2026-12-09); server checks left are listed in section 6
**Last review:** 2026-12-09
**Origin:** Plan made before the work

## 1. Objective

The two members of the household keep their recipes in the recipe book but have nowhere to
say what will be cooked on which day. Without a menu there is nothing the shopping list
([#39](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/39)) can be derived from.
The goal is a weekly menu, shared by the household, built from the recipes it already has.

A member opens the menu on the phone and sees Monday to Friday with lunch and dinner. Each
meal holds one or more recipes, each with its own number of servings. Both members add,
change, replace and remove recipes and always see the same menu. The current week and future
weeks can be planned; past weeks are read only. Weekends, the shopping list, the export and
scaling ingredient quantities are out of scope.

## 2. Context

- The refined story and its acceptance criteria are in [story.en.md](story.en.md). This plan
  does not repeat them.
- The backend is one .NET solution with one deployable service, `api` (recipe book, household
  and sessions). There is no menu service yet: the roadmap planned an empty `MenuPlanning`
  skeleton, but [story 48](../48/README.md) did not build it. This story builds the service.
- [Story 48](../48/README.md) delivered RabbitMQ and `Happymeal.Messaging`. The recipe book
  sends `recipe.published` (id, household, version, name, servings, tags, ingredients) and
  `recipe.hidden`. **Drafts are never sent**, so the planner can only offer published
  recipes. This narrows the story rule "recipes visible in the recipe list": a draft is
  visible in the list but cannot be planned until it is published. The owner agreed this
  narrowing on 2026-12-09. No consumer exists yet;
  this story builds the first one, which closes the pending work that story 48 left for it.
- [Story 45](../45/README.md) made sessions checkable by any service: an ES256 token whose
  claims carry the member and `household_id`, with the public key read from the API.
  Household membership is not replicated; a service trusts a valid token.
- Deployment today: `happymeal-deploy` treats `api` and `web` as required and `recognizer` and
  RabbitMQ as optional. One PostgreSQL container holds the single database `happymeal`.
  The reverse proxy (Caddy, inside the `web` image) forwards only `/api/*` to the API.
- The frontend is one Angular application with the session, i18n and recipe screens.

### Impact on what is deployed

- **New container and database.** `MenuPlanning` runs as another container and uses its own
  database and user inside the existing PostgreSQL container. A new password is needed in
  `/etc/happymeal/runtime.env`, the Compose file and `databases.conf` change, and the owner
  installs them as administrator with `install.sh` **before** merging into `develop` (steps
  3 and 7). PostgreSQL only creates its first database when its volume is empty, so the
  deployment creates the new database and user itself, in a way that can be repeated.
- **A failure of the menu service does not block the recipe book.** `MenuPlanning` is optional
  in the deployment, like the recognizer. If it fails, the API and the web stay deployed and
  only the menu screens stop working.
- **The proxy changes.** The `web` image gets a new route, `/api/menus*`, to `MenuPlanning`.
  The recipe book must keep working when that service is stopped. Checked on 2026-12-09
  with the Caddy version of the `web` image (2.11.4): with the upstream missing, Caddy
  starts, serves the application and `/healthz`, and answers `502` only on `/api/menus*`.
  Step 3 keeps a test of it.
- **The session token changes.** It gains the household size. Sessions issued before the
  deployment lack it for up to 15 minutes. `MenuPlanning` answers `401` to them and the
  frontend already refreshes the session and retries once after a `401`.
- **The queues of the menu service are born when it starts.** Messages published before that
  are not kept, so the recipes are resent once after the first start (step 7).
- **No data of the recipe book changes.** There is no migration of its database.

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| The household size travels as a claim in the session token (`household_size`). | One small, additive change. The household is fixed and the token is renewed every 15 minutes. | A local replica of household data, which needs a new event that nobody publishes today for data that hardly changes. |
| `MenuPlanning` is a separate service in the same solution, with its own database, migrations and images. | It follows the roadmap and [ADR 0003](../../adr/0003-reliable-messaging.md); recipes reach it only by messages. | Put menus in the existing API, which would couple the two and leave the messaging unused. |
| Same PostgreSQL container, a different database and its own user. | One extra line in `databases.conf`; no other container, volume or memory to pay on an 8 GB server. | A second PostgreSQL container: more isolation, more cost. |
| One Compose file, one deployment script and one SHA for all services. The service is built so that it could be deployed alone later (own images, own database, contact only through contracts). | Keeps this story about the menu, not about deployment machinery. | A separate Compose and deployment flow for `MenuPlanning`: duplicates the scripts, the CI job and the manual installation, and needs a shared network with the proxy. |
| `MenuPlanning` is optional in the deployment. | The recipe book already works and holds real data. | Required: a menu failure would stop the whole deployment. |
| Backend folders: `Shared/` (`Common`, `Contracts`, `Messaging`, and `Testing` from step 4), `RecipeBook/` and `MenuPlanning/`, each service with its own `src/`, `tests/` and `Dockerfile`. Moving code does not rename it: the recipe book keeps `Happymeal.*` names; the new service uses `Happymeal.MenuPlanning.*`. | Folders are short because the service folder gives the context; assembly and namespace names stay unique. Moving a service later is moving a folder. | Moving and renaming to `Happymeal.RecipeBook.*` (changes hundreds of files); names such as `BuildingBlocks`. |
| The reorganization is its own step and its own pull request, with only moves. | The diff can be reviewed and the later steps start from the final structure. | Mixing it with the new service. |
| The service only plans from recipes it has received, and it offers its own list of recipes that can be chosen. | The picker can only show what the service can accept, hidden recipes are never offered, and it works with the API stopped. | Reading the recipe list from the recipe book API: it includes drafts and could show a recipe that has not arrived yet. |
| The week starts on Monday in the time zone `Europe/Madrid`, configurable. A past week is one that ended before the current Monday. | The household is in Spain and the day changes at their midnight, not at UTC. | UTC. |
| Replacing a planned recipe keeps its servings. Replacing with a recipe already in that meal is refused. | Only the dish changes; the rule "no recipe twice in a meal" holds. | Resetting servings to the household size. |
| The day view is included, as a route over the same data. The home page stays the recipe list and the menu has its own entry; inside the menu the weekly view is the default. | The story asks for the weekly view as the main one and the day view as an option. | Leaving the day view out. |
| The server tells the warning: every planned recipe of a week carries `exceedsHouseholdSize`, and its recipe-hidden state. | One place decides the rule and both members see the same warning. | Computing it in the frontend. |
| Only published, not hidden recipes can be planned; a draft cannot until it is published. This narrows the story rule "visible in the recipe list". | Story 48 never sends drafts, and a published recipe cannot be edited, so what is planned is always the final version. | Publishing drafts too, which reopens story 48 and needs a rule for a planned draft that is edited or deleted. |
| The menu service is deployed once, at the final merge. Step 3 is verified with deployment tests in disposable containers and with Compose locally; the real server is first verified in step 7. | It is the normal flow of the story skills and the one story 48 followed. The service is optional, so a failure cannot stop the recipe book. | Merging steps 1 to 3 first to prove the empty service on the server: two merges into `develop` and an earlier manual installation. |
| The RabbitMQ test fixture moves to a small test-support project, `Shared/Testing` (`Happymeal.Testing`), used by the integration tests of both services. Fixtures tied to a service (its API factory and its database) stay in that service's tests. | The fixture is generic: it needs only the messaging library and Testcontainers. A copy of its 113 lines would drift. | A copy in each service. |

All the decisions above were agreed with the owner on 2026-12-09, one by one.

### Checks made while planning

No doubt is left open. Two behaviors that the plan relies on were tried on 2026-12-09 with
throwaway probes, outside the repository:

- **Proxy without the menu service.** With Caddy 2.11.4, the version of the `web` image, and
  the upstream `menuplanning` missing, Caddy starts, serves the application and `/healthz`
  and answers `502` only on `/api/menus*`. The route `/api/menus*` is placed before
  `/api/*`.
- **Session validation without the API.** A service that validates sessions with the standard
  `JwtBearer` and only the address of the API, with default settings, starts with the API down
  and answers its own `/health` with `200`. While the API is down it answers `401` to
  sessions, and answers `200` from the first request after the API is back, with no waiting.
  Once it has read the keys, it keeps accepting valid sessions while the API is down. So the
  service needs no special refresh settings. While the API is down nobody can sign in either.

## 4. Steps overview

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Reorganize the backend into `Shared`, `RecipeBook` and `MenuPlanning` folders | Move the projects, update the solution, the Dockerfile, CI, scripts and guides; no code changes | The solution builds, tests pass and the published images are the same; only paths changed |
| 2 · Add the household size to the session token | New `household_size` claim in the access token and its contract | A new session carries the member count; older sessions stay valid until they are renewed |
| 3 · Create the `MenuPlanning` service and deploy it as an optional component | Projects, own database and user, migration image, deployment, backup and `/api/menus*` route | Deployment tests start, migrate and check the service, and leave it out without stopping the recipe book when it fails |
| 4 · Keep in `MenuPlanning` a copy of the published recipes | First consumer of RabbitMQ: version rule, hidden recipes never seen, list of recipes that can be chosen | Published and hidden recipes are reflected, also out of order and repeated |
| 5 · Plan the meals of each week through the `MenuPlanning` API | The weekly menu and the rules of the story, with errors and warnings | Every acceptance criterion of the story is shown by tests against the API |
| 6 · Show and edit the weekly menu from the phone | Weekly and day views, picker, servings, warnings, Spanish and English | Two members see and change the same menu from the application |
| 7 · Deploy the menu to the server and verify it | Owner installation, merge, resend of recipes, release checks, guides and decision record | The menu works in production and the failed-message procedure is rehearsed there |

```mermaid
flowchart TD
    P1["1. Reorganize the backend"] --> P2["2. Household size in the token"]
    P1 --> P3["3. MenuPlanning optional service"]
    P3 --> P4["4. Copy of published recipes"]
    P2 --> P5["5. Plan the meals of each week"]
    P4 --> P5
    P5 --> P6["6. Menu on the phone"]
    P6 --> P7["7. Deploy and verify the menu"]
```

Steps 2 and 3 do not depend on each other and could be built in parallel; they do not touch
the same files after step 1.

## 5. Step descriptions

### Step 1 · Reorganize the backend into `Shared`, `RecipeBook` and `MenuPlanning` folders

**What we want to achieve**

Give each service its own folder before adding the second one, without changing behavior.

**What we will do**

- Move with `git mv`, so history is kept:
  `src/Happymeal.{Common,Contracts,Messaging}` to `Shared/`, and the recipe book projects and
  tests to `RecipeBook/src/{Domain,Application,Infrastructure,API}` and
  `RecipeBook/tests/{Unit,Integration}`. Project files keep their names; namespaces,
  assemblies and migrations do not change.
- Update `Happymeal.slnx` (with a solution folder per service) and the project references.
- Move the `Dockerfile` to `RecipeBook/Dockerfile`, with the build context still
  `Happymeal-BE` so it can copy `Shared`. Update `publish-images.sh` and the CI workflow
  (`testing.yml`).
- Update the commands and paths in `AGENTS.md`, `README.md`, `build.ps1`, the `skills/` guides
  and `docs/learning`. Older story documents keep their old paths: they are history.

**What you need to understand**

A project folder and its assembly name are independent. Moving a folder does not rename the
code in it. That is why this step can be reviewed as a list of renames.

**How we will check it is finished**

- `git diff -M --stat` against the previous commit shows renames and path edits, no logic.
- A Release build with code style has no errors; unit tests and, after asking, integration
  tests give the same results as before.
- The `api`, `migrate` and `web` images build with the same names, and
  `dotnet ef migrations bundle` still works from the new path.
- CI is green.

**If something fails**

Check relative paths in `ProjectReference` and the `COPY` lines of the Dockerfile first.

**Result of this step**

One pull request that only moves code: `Shared/`, `RecipeBook/`, the updated solution,
Dockerfile, workflow and guides.

### Step 2 · Add the household size to the session token

**What we want to achieve**

Let any service know how many members the household has, to default servings and to warn.

**What we will do**

- Add the integer claim `household_size` to the access token: the number of members of the
  household of the signed-in member. The session response does not change.
- Describe it in a contract file of this story, as an addition to the
  [contract of story 45](../45/implementation/contract.md). This plan is the owner's
  approval of that addition.
- Unit tests on the issuer and an integration test on the real sign-in and refresh.

**How we will check it is finished**

- A token issued after sign-in and after refresh contains `household_size` with the number of
  members.
- Existing tests of sessions and recipes pass without changes; a token without the claim is
  still accepted by the recipe book.

**Result of this step**

Changes in `RecipeBook/src/Application` and `Infrastructure`, their tests and the contract.

### Step 3 · Create the `MenuPlanning` service and deploy it as an optional component

**What we want to achieve**

A second service that starts, migrates its own database and can be deployed without putting
the recipe book at risk.

**What we will do**

- Create `MenuPlanning/src/{Domain,Application,Infrastructure,API}` and
  `MenuPlanning/tests/{Unit,Integration}` with the same layers and conventions as the recipe
  book, a `/health` endpoint and its `Dockerfile` with an API image and a `migrate` image.
  It references `Shared` and never the recipe book projects.
- Its own `MenuPlanningDbContext` and an empty first migration, in the database and user
  created for it. The service checks sessions with the address of the API only, as the
  contract of story 45 says, and reads the household from the token.
- Add `menuplanning` to the Compose files and `.env.example`, to `publish-images.sh`, and to
  `happymeal-deploy` as optional: create its database and user if missing, back it up,
  migrate it, start it and check it, after the API is verified. Add its line to
  `databases.conf`.
- Add the `/api/menus*` route to the Caddyfile.
- Extend `test-deploy.sh` and `test-install.sh`: a healthy service, a failed migration and a
  service that does not start, with the API and the web staying deployed.

**What you need to understand**

An **optional** component is deployed after the API is verified and recorded. If it fails,
the deployment reports it and leaves the rest as it is. This is how the recognizer already
works.

**How we will check it is finished**

- The deployment tests pass in the three cases above, and the web serves the recipe book with
  `menuplanning` stopped.
- With Compose locally, `/health` of the service answers and its database has the migration.
- The service starts without the API reachable and answers its health check; it answers
  `401` to requests with no valid session, and to valid ones only while it has not yet read
  the keys. After the API is back, valid sessions are accepted at once.

**If something fails**

The database and user are created by the deployment: check that step and the password in
`runtime.env` before looking at the migration.

**Result of this step**

`MenuPlanning/`, Compose, deployment and backup changes in `Happymeal-BE/deploy/` and the
Caddyfile in `Happymeal-FE/docker/`.

### Step 4 · Keep in `MenuPlanning` a copy of the published recipes

**What we want to achieve**

The menu service knows which recipes exist and which are hidden, without calling the recipe
book.

**What we will do**

- Consume `recipe.published` and `recipe.hidden` through the library, with its inbox. Store
  per recipe: id, household, name, servings, availability and the highest `version` applied.
- Apply the consumer rule of the [contract of story 48](../48/implementation/contract.md):
  ignore only a message strictly lower than the stored version, remember a hidden recipe even
  if it was never seen, and keep the last known name when a recipe is hidden.
- Add `GET /api/menus/recipes`: the available recipes of the caller's household, with an
  optional name filter, that the picker will use.
- Move `RabbitMqFixture` from the recipe book integration tests to the new test-support
  project `Shared/Testing` and use it from both services; fixtures tied to a service stay in
  its tests. Write the integration tests with RabbitMQ and PostgreSQL containers.

**What you need to understand**

Messages can arrive out of order and more than once. The version decides which one counts,
and the inbox stops a repeated delivery from having a second effect.

**How we will check it is finished**

- A published recipe appears in the list; a hidden one disappears from the list but is kept.
- `recipe.hidden` arriving before `recipe.published` of the same or a lower version leaves
  the recipe hidden; a repeated message changes nothing.
- A recipe of another household never appears.
- After `resend-recipes`, every published recipe is reflected.

**Result of this step**

Consumers and the copy in `MenuPlanning/src`, their tests, the list endpoint and
`Shared/Testing`.

### Step 5 · Plan the meals of each week through the `MenuPlanning` API

**What we want to achieve**

All the rules of the story enforced by the service, not by the screen.

**What we will do**

- Model `WeeklyMenu` (household and Monday of the week) with its meals (Monday to Friday,
  lunch or dinner) and planned recipes (recipe and servings). A week is created on the first
  change. A recipe is unique within a meal.
- Endpoints under `/api/menus`, shaped as: read a week; add a planned recipe to a meal
  (servings optional, default `household_size`); change its servings; replace it; remove it.
  The exact routes and payloads are fixed in the story contract before the code.
- Rules: servings of at least 1 (`400`); a duplicate in the same meal is refused and the
  existing one kept; a past week is refused and stays as it was; a hidden, unknown or
  other-household recipe cannot be added (`404`); replace keeps the servings.
- The week answer carries, per planned recipe: name, servings, whether the recipe is hidden
  and `exceedsHouseholdSize`, plus the household size. A hidden recipe already planned stays.
- "Today" comes from `TimeProvider` and the zone `MenuPlanning:TimeZone` (default
  `Europe/Madrid`). Add the error codes to `docs/api-error-codes.md`.

**How we will check it is finished**

- Tests show each criterion of the happy path, errors and edge cases of the
  [story](story.en.md), including a recipe hidden after being planned, a recipe with more
  servings than the household and the same recipe in two meals changed independently.
- Two members acting on the same meal: the last change saved wins and both read it.
- Week limits are covered: the Monday after midnight in Madrid, and the last day of the
  previous week.

**Result of this step**

The domain, handlers and controllers of `MenuPlanning`, with unit and integration tests.

### Step 6 · Show and edit the weekly menu from the phone

**What we want to achieve**

The two members use the menu from the application, not from the API.

**What we will do**

- Add the menu route and an entry to it, a weekly view (default) laid out for a phone and a
  day view, with navigation between weeks; past weeks have no editing controls.
- Add, change servings, replace and remove a recipe, with the picker fed by
  `GET /api/menus/recipes`. Show the servings warning without blocking, and the hidden
  warning with a link to read the recipe.
- All text in Spanish and English through the typed catalogs; translate API codes, never
  server prose; keep unsaved input across failures.
- Unit tests and a Playwright check of the main flow.

**How we will check it is finished**

- `npm run format:check`, `npm test -- --watch=false` and `npm run build` pass.
- The Playwright flow plans a week, changes and replaces a recipe, sees the servings warning
  and the hidden warning, and finds a past week read only.
- Reviewed at phone width.

**Result of this step**

New files in `Happymeal-FE/src/app`, routes, messages and Playwright specs.

### Step 7 · Deploy the menu to the server and verify it

**What we want to achieve**

The menu running for the household and an owner able to operate it.

**What we will do**

- The owner adds the `MenuPlanning` database password to `runtime.env` and reinstalls with
  `install.sh`; then the merge happens.
- Follow the deployment and verify it: add a check for `/api/menus` (expected `401` without a
  session) to the release checks.
- When `MenuPlanning` has started once, run `resend-recipes` and check the copy.
- Rehearse on the server the failed-message procedure that story 48 left unverified.
- Document: guide to operate `MenuPlanning` next to the deployment guides, a decision record
  (ADR 0004) on the service structure, database and optional deployment, the functional wiki
  page of the weekly menu, and the update of the roadmap.

**How we will check it is finished**

- The deployment ends with the API and the web healthy and `menuplanning` running.
- Both members sign in and see the same menu; the recipes available are the published ones.
- A test message moved from `menuplanning.*.failed` back to its queue is processed.

**If something fails**

The API and the web stay deployed: check the `menuplanning` logs and that its database
password in `runtime.env` is the one used to create the user.

**Result of this step**

Guide in `Happymeal-BE/deploy/`, ADR in `docs/adr/` and the wiki, and the roadmap update.

## 6. Story closing

### Final result

Delivered and deployed to the homelab on **2026-12-09** (merge `d0e1dab`, fourth deployment attempt). The household plans the weekly menu from the web application: Monday to Friday, lunch and dinner, several recipes per meal, servings per planned recipe, past weeks read only, last change wins, hidden recipes kept with a warning, Spanish and English. `MenuPlanning` runs as an optional service with its own database and is the first consumer of the messages of story 48. Pull requests: [#78](https://github.com/juampiii/HappyMeal/pull/78) (backend), [#79](https://github.com/juampiii/HappyMeal/pull/79) (frontend), [#81](https://github.com/juampiii/HappyMeal/pull/81) (retry of colliding week writes) and [#80](https://github.com/juampiii/HappyMeal/pull/80) (final, into `develop`).

### Changes from the plan

| Step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 7 | 2026-12-09 | `smoke-test.sh` removes `/tmp/body` before each fetch | `wget` writes no body on 502, so a stale body made the 502 checks wrong | Skip body checks on 502 | Remove the `rm -f` prefix | Orchestrator (from fe1) |

| 7 | The owner reinstalls with `install.sh` before the merge | Done after the merge, with a stale package at first. The Compose file and the deployment script installed on the server were the old ones, so deployment attempts 1 to 3 did not start `menuplanning`; attempt 4 did | The deployment still ended healthy each time because the service is optional |

| 7 | Rehearse the failed-message procedure on the server | Not done | Left to task [#53](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/53) |

| 7 | Both members sign in and see the same menu | Reported by the owner for one member (published recipes listed, a new recipe searched and assigned); the two-member check on phones was not done | Left to task #53 |

| 7 | Update of the roadmap | Not done | The roadmap is not in `develop` (it is on the branch `docs/roadmap-plan`); the epic and the wiki page `Architecture and services` were updated instead |

Other decisions taken during the implementation are in [decisions.md](implementation/decisions.md).

### Validation

Verified:

- On the last code head: Release build with code style without errors; `MenuPlanning` 95 unit and 118 integration tests, recipe book 231 unit and 176 integration tests; frontend format, 165 unit tests, production build and 6 Playwright tests of the menu (desktop and mobile widths, API mocked).
- CI of the final pull request (#80) passed after the retry fix (#81 and commit `16828f7`).
- Deployment tests (`test-deploy.sh`, `test-install.sh`, `test-backup.sh`) in disposable containers: reported by the implementers, not run again by the orchestrator.
- After the deployment (run 102, attempt 4): `/` answers `200`, `/api/recipes` and `/api/menus/recipes` answer `401` (release checks, commit `d0e1dab`).

Reported by the owner (2026-12-09): the `menuplanning` container is running; after `resend-recipes` the published recipes appear in the planner; a recipe published by hand appeared at once and could be searched and assigned; the packages of `MenuPlanning` were already public when checked.

Not verified:

- The failed-message procedure on the server with a `menuplanning.*.failed` queue.
- The two-member check on phones (a change by one appears for the other).
- The frontend end to end against the real backend as an automated test (Playwright ran with the API mocked).
- What the menu screens show with the service stopped: by reading the code, an error message with a retry button, with the generic wording "changes could not be saved".

The deployment needed four attempts. Attempts 1 to 3 ended healthy without starting `menuplanning` because the Compose file and the deployment script installed on the server were the old ones; a stale package had been reinstalled. Lesson: check with `grep -c menuplanning /usr/local/sbin/happymeal-deploy /etc/happymeal/compose.testing.yml` after reinstalling (requirement 2 of [operations.md](implementation/operations.md)).

### Pending work and limits

- Task [#53](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/53): rehearse the failed-message procedure on the server, check with two members on phones, run the frontend tests against the real backend, and the minor items below.
- Minor: a `recipeId` that is not a uuid answers `request.invalid`; after five collisions in a row every write answers `menu.recipeAlreadyInMeal`; a servings error would not show in the replace and remove panels (no known path); a failed load of the menu shows the generic "changes could not be saved" text.
- Accepted limits: last change wins; past weeks are read only; drafts cannot be planned; a recipe hidden after being planned stays with a warning; failed messages are handled by hand; old messages are not purged; sessions issued before the deployment lack `household_size` for up to 15 minutes; the CI does not run on pull requests into the story branch (it runs on the final pull request).
- The roadmap is not in `develop`; it was not updated.

## 7. Final technical reference

| What | Where |
| --- | --- |
| Services | `Happymeal-BE/MenuPlanning` (API, Application, Domain, Infrastructure, tests); shared code in `Happymeal-BE/Shared` |
| Public contract | [contract](implementation/contract.md): `/api/menus` |
| Frontend | `Happymeal-FE/src/app/menu` |
| Tables | Schema `MenuPlanning` of database `menuplanning`: `Recipes`, `InboxMessages`, `WeeklyMenus`, `Meals`, `PlannedRecipes` |
| Settings | `ConnectionStrings__MenuPlanning`, `Authentication__ApiAddress`, `Messaging__*`, `MenuPlanning__TimeZone` (default `Europe/Madrid`) |
| Secret | `MENUPLANNING_DB_PASSWORD`: password of the database user `menuplanning` (`/etc/happymeal/runtime.env`, local `.env`) |
| Deployment | [deploy guide](../../../Happymeal-BE/deploy/README.md); images `happymeal-menuplanning` and `happymeal-menuplanning-migrate`; loopback port `8093`; backup line in `databases.conf` |
| Operation | [messaging guide](../../../Happymeal-BE/deploy/messaging.md) (Spanish) for failed messages |
| Decision | [ADR 0004](../../adr/0004-menu-planning-service.md) |
| Wiki | `Functional/Weekly-menu`, `Technical-decisions/0004-menu-planning-service` |
| Run records | [decisions](implementation/decisions.md), [operations](implementation/operations.md) |

## 8. Keywords

weekly menu, meal planning, MenuPlanning, RabbitMQ consumer, household, servings, session
token, deployment
