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
| 12 | 2026-12-03 | The manual `docker-compose.prod.yml` does not get the recognizer | The plan names the local and testing Compose files; without it only recognition is unavailable | Add the service and its image transfer steps | Add the service later | Orchestrator |
| 13 | 2026-12-03 | A number such as `1.000` (one to three digits not starting with 0, a point and exactly three digits) is not read: the line is marked `notUnderstood` | In Spanish it can mean one thousand; no number is made up | Read the point as a decimal separator | Change the quantity rule | Orchestrator |
| 14 | 2026-12-03 | A leading list bullet (`-`, `*`, `•`) is ignored when reading a line; the original text is kept. `cuarto`, `docena` and `par` are marked, not read as part of the name | Pasted lists often carry bullets; those words are amounts the rules do not convert | Leave bulleted lines not understood | Change the rules | Orchestrator |
| 15 | 2026-12-03 | The optional recognizer image pull in `happymeal-deploy` gets a time limit (review finding) | A stalled pull would hold the deployment lock | No limit, as the other pulls | Remove the limit | Orchestrator |
| 16 | 2026-12-03 | A line with a number the rules cannot place (for example a pack size, `2 yogures de 125 g`) is marked `notUnderstood`; `%` figures are kept in the name | No number is guessed or hidden in a name without warning | Add rules for pack sizes | Add the rule later | Orchestrator |
| 17 | 2026-12-03 | `Microsoft.Extensions.Options.ConfigurationExtensions` goes from 10.0.13 to 10.0.15 in Infrastructure | Refit 17.1.0 needs it; restore fails otherwise | An older Refit version | Revert with the package | Orchestrator |
| 18 | 2026-12-03 | With an amount, `de` before a known measure is skipped (`3/4 de litro de leche` is 0.75 l of leche); `cc` and `c.c.` are marked as unknown units (branch review finding) | Common Spanish wording that was read as units without a mark | Mark the whole line as not understood; read `cc` as `ml` | Change the unit rules | Orchestrator |
| 19 | 2026-12-04 | The three Rust guides are rewritten with a fixed template per concept (idea without code, C# comparison, minimal example, repository code, summary and exercises) plus an opening chapter on reading Rust | The owner found part 1 too abrupt for a first contact with Rust and approved the template | Keep the guides as delivered | Revert the rewrite commit | User |
| 20 | 2026-12-04 | The browser test that failed after #59 polls the editor rows; #60 was retargeted to `develop` with that fix and the guide commands | Nothing was deployed; the test read the editor before it was drawn | Re-run the failed run and hope it passes | Revert the commit | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 6 | Guides with the format of `DevFlow/docs/learning/langgraph-01-basics.md` | Rewritten with a template the owner approved, after an opening chapter on reading Rust | The first version was too abrupt for a first contact with Rust |
