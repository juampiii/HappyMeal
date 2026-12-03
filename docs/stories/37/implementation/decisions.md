# Decisions · 37 · Enter ingredients as free text

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-03 | Four parallel roles (`rec`, `be`, `fe`, `iac`) with disjoint scopes and the contract in `contract.md` | The contract can be fixed before coding | Sequential, backend first | - | User |
| 2 | 2026-12-03 | Build and test Rust in Docker containers; nothing installed on the host | Rust is not installed | Install `rustup` | - | User |
| 3 | 2026-12-03 | Rust crates: `axum`, `tokio`, `serde`, `serde_json` | Agreed in the plan | - | Remove from `Cargo.toml` | User |
| 4 | 2026-12-03 | The API calls the recognizer with Refit (`Refit.HttpClientFactory` 17.1.0, MIT; brings `Refit`, `ReactiveUI.Primitives` and `Microsoft.Extensions.Http`) in Infrastructure | The user asked for Refit | Hand-written typed `HttpClient` with `Microsoft.Extensions.Http` | Replace the client class and package | User |
| 5 | 2026-12-03 | A recognizer that fails to deploy turns the workflow red; API and web stay deployed, no recovery state. No published ports, 64 MB limit | Same behaviour as the web container | Green with a warning | Change `happymeal-deploy` | User |
| 6 | 2026-12-03 | Run integration and browser tests locally; download the needed images and packages; push and open pull requests; clean local resources | Role pull requests into the story branch do not run CI | Leave tests to the final pull request | - | User |
| 7 | 2026-12-03 | Local development Compose publishes the recognizer on `127.0.0.1:8092`; `appsettings.Development.json` points there | The API runs on the host with `dotnet run` | Run the API only in Compose | Edit both files | Orchestrator |
| 8 | 2026-12-03 | The container health check is a subcommand of the recognizer binary | The runtime image needs no `curl` | Install `curl` in the image | Edit the Dockerfile | Orchestrator |
| 9 | 2026-12-03 | When several marks apply, the order is `tooLong`, `notUnderstood`, `range`, `vagueAmount`, `unknownUnit` | The contract allows one mark per line | A list of marks | Reorder the rules | Orchestrator |
| 10 | 2026-12-03 | No test-only Rust dependencies; HTTP behaviour is tested with the standard library and `tokio` | New dependencies need the user | `tower` or `reqwest` as dev dependencies | Add them later | Orchestrator |
| 11 | 2026-12-03 | Do not merge `develop` into the story branch now; it is ahead only with the closing documents of story 49 | No code differs; Git merges it at the final pull request | Update the story branch first | Merge `develop` into the story branch | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
