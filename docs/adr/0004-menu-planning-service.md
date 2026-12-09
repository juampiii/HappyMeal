# ADR 0004 · MenuPlanning as a separate service

- **Date:** 2026-12-09
- **Status:** Accepted. Deployed to the homelab and verified on 2026-12-09.
- **Story:** [38](../stories/38/README.md)
- **Builds on:** [ADR 0003](0003-reliable-messaging.md), of which it is the first consumer. It does not change it.
- **Operating guide:** [Happymeal-BE/deploy/README.md](../../Happymeal-BE/deploy/README.md)

## Context

The two members of the household need a weekly menu (Monday to Friday, lunch and dinner) built from the recipes they already have, and the future shopping list will be derived from it. Until this story the backend had one deployable service, `api` (recipe book, household and sessions), and no consumer of the messages that ADR 0003 introduced.

Constraints that shaped the decision:

- The recipe book already works and holds real data. A menu failure must not put it at risk.
- Recipes reach other services only by messages. The recipe book sends `recipe.published` and `recipe.hidden` and never sends drafts, so only published recipes can be planned. This narrows the story rule "recipes visible in the recipe list"; the owner agreed to it.
- Sessions are ES256 tokens that any service can check with the public key read from the API (story 45). Household membership is not replicated.
- The homelab has 2 cores and 8 GB of RAM, with one PostgreSQL container and one Compose file.

## Options considered

| Topic | Chosen | Discarded, and why |
| --- | --- | --- |
| Where menus live | A separate service, `MenuPlanning`, in the same solution, with its own database, migrations and images | Menus inside the existing API: it would couple the two and leave the messaging unused |
| Database | The same PostgreSQL container, with its own database and user | A second PostgreSQL container: more isolation, more cost on an 8 GB server |
| Deployment flow | One Compose file, one deployment script and one SHA for all services. The service is built so it could be deployed alone later (own images, own database, contact only through contracts) | A separate Compose and deployment flow: it duplicates scripts, the CI job and the manual installation, and needs a shared network with the proxy |
| Failure of the service | Optional in the deployment | Required: a menu failure would stop the whole deployment |
| Household size | A `household_size` claim in the session token | A local replica of household data: it needs a new event that nobody publishes, for data that hardly changes |
| Recipes available to plan | Only the copy received by messages; its own list `GET /api/menus/recipes` | Reading the recipe list from the recipe book API: it includes drafts and could show a recipe that has not arrived yet |
| Drafts | Cannot be planned until published | Publishing drafts too: it reopens story 48 and needs a rule for a planned draft that is edited or deleted |
| Week boundaries | Monday in the time zone `Europe/Madrid`, configurable | UTC: the day would change at UTC midnight and not at the household's |

## Decision

`MenuPlanning` is a separate service. It is a second deployable in the same solution, with its own database and user inside the existing PostgreSQL container, its own EF schema, its own migrations, and its own API and `migrate` images (`happymeal-menuplanning`, `happymeal-menuplanning-migrate`). It references `Shared` and never the recipe book projects.

- **Recipes by messages only.** It keeps a copy of the published recipes (id, household, name, servings, availability and the highest version applied) fed by `recipe.published` and `recipe.hidden`. A message strictly lower than the stored version is ignored, and a recipe hidden before it was ever seen is remembered. At equal versions, hidden wins in either order. After the first start, `resend-recipes` fills the copy, because its queues are born when it starts.
- **Sessions.** It validates sessions with the standard `JwtBearer` (ES256), using only the address of the API. It starts and answers `/health` with the API down. The token gains the integer claim `household_size`; a token without it gets `401`.
- **Optional deployment.** It is deployed after the API is verified, and a failure never stops the API or the web. The deployment checks `127.0.0.1:8093/health` on the loopback port. The `web` proxy sends `/api/menus*` to it. With the service down, the proxy still serves the application and answers `502` only on `/api/menus*`.
- **Last change wins.** Planned recipes have no concurrency token and requests carry no version. Two members changing the same meal end with the last saved change.
- **Weeks.** The week starts on Monday in the zone `MenuPlanning:TimeZone` (default `Europe/Madrid`). A week that ended before the current Monday is past and read only.
- **Collisions.** A unique violation (two requests creating the same week or adding the same recipe to a meal) is retried up to five times and then answers `menu.recipeAlreadyInMeal`. The first version made two attempts. A concurrency test failed in CI on the final pull request, and the fix raised it to five.

## Consequences

Easier:

- The recipe book is isolated from the menu: its data, migrations and deployment do not depend on the new service, and the menu works with the API stopped once it has read the keys.
- Later services can follow the same structure: own database, images and migrations, and contact only through contracts.

Harder:

- One more container, database, secret (`MENUPLANNING_DB_PASSWORD`), migration image and backup line to operate. The first deployment needs the owner's manual steps described in the operating guide.
- The copy of the recipes can lag or be missing: the service receives nothing published before its queue existed, so it needs `resend-recipes`.

Accepted limits:

- No purge of old data, as in ADR 0003.
- A recipe hidden after being planned stays in the planned menus, with a warning.
- Failed messages are handled by hand, as the messaging guide says (`Happymeal-BE/deploy/messaging.md`).
- Past weeks cannot be changed.
- Drafts cannot be planned until they are published.
- Sessions issued before the deployment lack `household_size` for up to 15 minutes. `MenuPlanning` answers `401` to them, and the frontend refreshes the session and retries once.
- While the API is down nobody can sign in.

To watch: the optional deployment can leave the menu stopped while everything else looks healthy. The deployment job reports it. This happened in the first deployment attempts of story 38: the installed Compose file and deployment script were the old versions, so the service was never mentioned and the deployment still ended healthy.

## People involved

- **The owner** took the starting decisions in the agreed plan of story 38, one by one, on 2026-12-09. These cover the options above: the service, database, deployment flow, optional deployment, claim, copy by messages, drafts and time zone.
- **Decisions made during the implementation** are in [decisions.md](../stories/38/implementation/decisions.md). The owner did not take most of them, and they are not presented as the owner's. Among them: the equal-version rule (hidden wins), no concurrency token, the loopback port 8093 and the retry count. The routes and the contract were approved by the owner on 2026-12-09.

## Links

- Story: [38](../stories/38/README.md)
- Contract: [contract.md](../stories/38/implementation/contract.md)
- Operational requirements: [operations.md](../stories/38/implementation/operations.md)
- Pull requests: [#78](https://github.com/juampiii/HappyMeal/pull/78) (backend), [#79](https://github.com/juampiii/HappyMeal/pull/79) (frontend), [#81](https://github.com/juampiii/HappyMeal/pull/81) (retry fix), [#80](https://github.com/juampiii/HappyMeal/pull/80) (final)
- Related record: [ADR 0003](0003-reliable-messaging.md)
