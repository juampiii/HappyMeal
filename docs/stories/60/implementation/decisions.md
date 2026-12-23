# Decisions · 60 · Improve failure handling in the RabbitMQ consumer

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-23 | One backend role with three substeps, one per plan step, in order | Steps 1 and 2 change the same method | Parallel writers | - | User |
| 2 | 2026-12-23 | Integration tests run locally; commit, push and pull requests allowed; local resources removed without asking | The role pull request gets no CI run | Leave the tests to the final pull request | - | User |
| 3 | 2026-12-23 | A missing, empty or blank `type` makes a message unreadable; any non-blank value is accepted | The story asks for a present, valid property and a moved-back message keeps its type | Compare it with the type of the endpoint | Change the check in `Read` | Orchestrator |
| 4 | 2026-12-23 | The number of an attempt span follows the retries used, so it repeats after a database wait | The wait does not use a retry | A separate attempt counter | Add a counter in `ProcessAsync` | Orchestrator |
| 5 | 2026-12-23 | `schema-version` is valid when the header holds any integer; a missing or null header, text, boolean or fraction is unreadable. The range is not checked | `Convert.ToInt32` read null as 0 and true as 1 | Reject values below 1 | Change `ReadSchemaVersion` in `RabbitMqConsumer` | Orchestrator |
| 6 | 2026-12-23 | If a test confirms that each database check writes EF Core retry lines, the check may skip the retrying strategy (a direct query on the connection of the context) instead of calling `CanConnectAsync()`. The check also runs outside the message trace | The log must show only the start and the end of a wait, and a long outage must not grow one trace | Raise the log level of EF Core, which also hides real retries | Go back to `CanConnectAsync()` in `CanReachDatabaseAsync` | Orchestrator |
| 7 | 2026-12-23 | Any check that does not succeed, an exception included, counts as unreachable | The check is the only test of the cause | Restart the consumer session on other errors | Narrow the catch in `CanReachDatabaseAsync` | Orchestrator |
| 8 | 2026-12-23 | The 5-second limit is the token of the query. Against a server that accepts the connection and never answers a check lasts about 15 seconds (measured with the new query) | Same as what the plan measured; a hard cut would leave the open running on a disposed context | `WaitAsync` around the call | Change `CanReachDatabaseAsync` | Orchestrator |
| 9 | 2026-12-23 | Fields of the body are not validated: an explicit null or a number written as text still reaches the handler | The plan leaves the fields of the body to the handler | Stricter serializer options | Change the options in `Read` | Orchestrator |

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 2 | Check the database with `CanConnectAsync()` | `SELECT 1` on the connection of the context, outside the trace | `CanConnectAsync()` wrote one EF Core line per check, confirmed with a real outage |
