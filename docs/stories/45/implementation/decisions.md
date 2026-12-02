# Decisions · 45 · Household authentication for multiple services

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-02 | `Households` has `Id`, `Name` and audit fields; one household with a fixed id inserted by the migration | Owner chose to add a name | No name; random id | New migration | User |
| 2 | 2026-12-02 | Public contract as written in `contract.md`, issuer stays `happymeal` | Approved | Issuer as a URL, which needs one more setting | Change the contract with approval | User |
| 3 | 2026-12-02 | Key setting `JWT_PRIVATE_KEY`, base64 PKCS#8 DER on one line | Approved | PEM with escaped line breaks | Change setting and parser | User |
| 4 | 2026-12-02 | Commit, push, open PRs, run integration tests locally, clean local resources | Approved | | | User |
| 5 | 2026-12-02 | The household is named `Home` | The story has no household management and nothing shows the name | Ask for a name or add a setting | Update the row | Orchestrator |
| 6 | 2026-12-02 | The API takes the caller's household from the member record, not from the `household_id` claim; the claim is for other services | The API already reads the member on each request; step 1 comes before the claim exists | Trust the claim | Change the current-user lookup | Orchestrator |
| 7 | 2026-12-02 | Also update `docker-compose.yml` | It reads the old secret too | Leave the local Compose broken | Revert the file | Orchestrator |
| 8 | 2026-12-02 | Check in `Happymeal-FE/docker/smoke-test.sh` that `/.well-known` is not forwarded to the API | Step 3 asks to check the documents are not public; this test already checks `/health` the same way | Manual check only | Remove the check | Orchestrator |
| 9 | 2026-12-02 | Roles `be` and `iac` run in parallel | The contract fixes what they share and their scopes do not overlap | Sequential | None needed | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 1 | A household table with one household | The household also has a name | Owner's decision at intake |
| 4 | `compose.testing.yml` and `docker-compose.prod.yml` | Also `docker-compose.yml` | It reads the same setting |
