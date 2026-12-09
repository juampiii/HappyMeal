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

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
