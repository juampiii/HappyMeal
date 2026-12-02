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
| 10 | 2026-12-02 | Generation command pipes through `openssl pkcs8 -topk8` | The first command produced SEC1 DER, not the PKCS#8 of the contract | Accept SEC1 | Change contract, files and parser | User |
| 11 | 2026-12-02 | `ICurrentHousehold` resolves the household from the member record by the token email; handlers pass it to the repository. One more query per recipe request | Follows decision 6; putting it in `ICurrentUser` creates a dependency cycle | EF global query filter | Replace the implementation | Orchestrator |
| 12 | 2026-12-02 | Fixed household id `019b2f4e-7c1a-7d3b-9e52-4a8f6c0d1b27`; `Households.Name` at most 100 characters | The contract gives no values | Other values | Edit before release | Orchestrator |
| 13 | 2026-12-02 | Update the architecture skill references that describe recipe names as unique on name alone | B1 made them stale | Leave them | Revert | Orchestrator |
| 14 | 2026-12-02 | `JwtSigningKey` singleton parses the key and exposes the public key and `kid`; `IAccessTokenIssuer.Issue` takes the household id | One place for signing, validation and the key documents | Parse in `JwtOptions` on each use | Move the parsing back | Orchestrator |
| 15 | 2026-12-02 | The key documents are served by an API controller without an Application query; `jwks_uri` ignores any path base | Protocol plumbing with no business rule; matches the contract | Query through `ISender` | Move behind a query | Orchestrator |
| 16 | 2026-12-02 | The test checker uses an in-memory network, a 30 s clock skew and HTTP metadata | Deterministic, same tolerance as the API, services reach it inside the server | Real ports; default 5 minute skew | Edit the test service | Orchestrator |
| 17 | 2026-12-02 | The release guide packages the deploy folder with `git archive` from the story branch on origin | The story branch is not what the main checkout has | `tar` of the local folder | Edit the guide | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 1 | A household table with one household | The household also has a name | Owner's decision at intake |
| 4 | `compose.testing.yml` and `docker-compose.prod.yml` | Also `docker-compose.yml` | It reads the same setting |

## Findings for the services that check sessions (#38)

Measured in B3 with .NET 10 defaults: the first request with a new `kid` is rejected before the
documents are read again; further re-reads are limited to one every 5 minutes; and without a
restart a service still accepted tokens of the old key after reading the new one. A restart after
a suspected leak is therefore mandatory.

## Minor findings left open

- `Household.Create` guards its arguments instead of using params and `Result`.
- `JwtSigningKey.PrivateKey` is public and could be internal; decoded key bytes are not zeroed.
- The deployment guide does not list `openssl` among the server tools, does not say what to do
  after a leak while `needs-recovery` exists, and one architecture reference says every recipe
  read takes the household id (the id existence check does not).
