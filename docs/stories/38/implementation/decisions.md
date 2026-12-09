# Decisions · 38 · Plan the weekly menu

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-09 | Two roles in one repository: `be` (`Happymeal-BE` and `.github/workflows`, including `deploy/`) and `fe` (`Happymeal-FE`). Step 7 is for the wrap-up. | `deploy/` depends on the Dockerfile of the new service | A separate `iac` role | Edit the manifest | User |
| 2 | 2026-12-09 | Parallel mode with the contract in `contract.md` | The plan fixes rules, errors and the week shape | Sequential | Mark the contract as changed and rework the frontend | User |
| 3 | 2026-12-09 | Permissions: commit, push and open pull requests, local integration tests, automatic local cleanup | Same as story 48 | | | User |
| 4 | 2026-12-09 | Servings error reuses the existing code `validation.positive` | It already exists in the catalog | A new `validation.min` code | Rename in contract and code | Orchestrator |
| 5 | 2026-12-09 | Routes carry `days/{day}/meals/{mealType}`; planned recipe id is a server-chosen uuid; replace is `PUT .../recipes/{id}/recipe` | The plan leaves routes to the contract; this keeps the resource tree readable and replace idempotent | Query-string or body-addressed meals | Needs a contract change approved by the user | User (contract approved 2026-12-09) |
| 6 | 2026-12-09 | The proxy upstream is `menuplanning:8080` (same convention as `api:8080`); the backend must expose the Compose service `menuplanning` on container port 8080 | Follows the existing convention, no variable | Another port or a variable | Change one `reverse_proxy` line in the Caddyfile | Orchestrator (from fe1) |
| 7 | 2026-12-09 | `smoke-test.sh` removes `/tmp/body` before each fetch | `wget` writes no body on 502, so a stale body made the 502 checks wrong | Skip body checks on 502 | Remove the `rm -f` prefix | Orchestrator (from fe1) |
| 8 | 2026-12-09 | Helpers `mondayOf`/`formatWeekStart` use the browser's local calendar; the server stays the authority on past weeks through `isPast` | Needed for week navigation | Wait for the views | Delete the helpers | Orchestrator (from fe2) |
| 9 | 2026-12-09 | The navigation (Recipes, Menu) is shown only when signed in; home stays the recipe list | Routes are guarded | Show always | Remove the `@if` in app.ts | Orchestrator (from fe2) |
| 10 | 2026-12-09 | The week is the query parameter `?week=yyyy-MM-dd` on `/menu` (omitted for the current week); an invalid value falls back to the current week. A small Playwright spec checks 375px width | Simplest way to keep the week in the URL | Path parameter `/menu/:week` | Change the route and helpers in menu-page.ts | Orchestrator (from fe3) |
| 11 | 2026-12-09 | Compose and `publish-images.sh` gained `dockerfile: RecipeBook/Dockerfile` / `--file` for the backend images | The Dockerfile moved; image names and tags unchanged | A stub Dockerfile at the context root | Revert two lines and move the Dockerfile back | Orchestrator (from be1) |
| 12 | 2026-12-09 | One line of `Happymeal-FE/README.md` was fixed from the backend branch (scope exception) | Stale command path after the move | Fix it on the frontend branch | Revert commit 0d7490e | Orchestrator (from be1) |
| 13 | 2026-12-09 | Day view is `/menu/day/:day?week=`; meal rendering extracted into a shared `MenuMeal` component used by both views; previous/next day links are not rendered at Monday and Friday; an unknown day redirects to `/menu` | Reuse fe3, no weekend reach | Disabled buttons at the ends | Edit menu-day-page.ts | Orchestrator (from fe4) |
| 14 | 2026-12-09 | After each change the pages refetch the week silently; picker search runs on open and on submit with no debounce; one client message `menu.servingsInvalid` covers below 1 and non-integers | The view shows the server's answer so both members converge; no new dependency | Patch local state; debounced search | Edit menu-page.ts, menu-day-page.ts, menu-meal.ts | Orchestrator (from fe5) |
| 15 | 2026-12-09 | The Playwright API mock lives in `e2e/menu-api.ts`; `menu-week.spec.ts` (375px) stays beside the new `menu-flow.spec.ts` | Reuse by later specs; the 375px check is not duplicated | Inline mock; merge specs | Inline or merge | Orchestrator (from fe6) |
| 16 | 2026-12-09 | `household_size` is read with a new repository method `CountByHouseholdAsync` from `SessionIssuing` (now `IssueAsync`); the claim is an `int` (`ClaimValueTypes.Integer32`); no migration; the commit of be2 was made by the orchestrator after the user agreed, because the subagent's commit was denied by the permission system | Smallest change; the user said yes to the orchestrator committing | Load the member list | Revert d173ca7 | User / Orchestrator (from be2) |
| 17 | 2026-12-09 | MenuPlanning settings: `ConnectionStrings__MenuPlanning` and `Authentication__ApiAddress` (`http://api:8080`, validated at startup, does not contact the API); database and user `menuplanning`, EF schema `MenuPlanning`, history table in `public`, so the user must own its database | Mirrors the recipe book; the plan names no settings | Other key names | Rename in the options and the DbContext while the migration is empty | Orchestrator (from be3a) |
| 18 | 2026-12-09 | Session checks fail in `OnTokenValidated` so a token without `household_size` answers 401 (an authorization policy would give 403); the 401 body is ProblemDetails `auth.unauthenticated`; no HTTPS redirection, no OpenAPI; migrations run on start only in Development | Contract says 401 | Authorization requirement | Move the check into a requirement | Orchestrator (from be3a) |
| 19 | 2026-12-09 | Compose services `menuplanning` and `menuplanning-migrate`, images `happymeal-menuplanning` and `happymeal-menuplanning-migrate`; health checked by the deployment with curl on `127.0.0.1:8093/health` (loopback port), no Docker HEALTHCHECK | The `migrate` name is taken; the aspnet image has no curl | A HEALTHCHECK in the Dockerfile | Rename in Compose, publish-images.sh, happymeal-deploy and the tests | Orchestrator (from be3b) |
| 20 | 2026-12-09 | `MENUPLANNING_DB_PASSWORD` is limited to `[A-Za-z0-9._~+/=-]`, sent to psql by stdin, re-applied to the role on every deployment; mandatory in the testing Compose file and checked by install.sh; no dump of the menu database before its migration (only scheduled backups) | No quoting problems, the password stays out of command lines, a change takes effect | Any characters; a pre-migration dump | Edit prepare_menuplanning_database; add the dump step | Orchestrator (from be3b) |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
