# Decisions · 60 · Improve failure handling in the RabbitMQ consumer

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-23 | One backend role with three substeps, one per plan step, in order | Steps 1 and 2 change the same method | Parallel writers | - | User |
| 2 | 2026-12-23 | Integration tests run locally; commit, push and pull requests allowed; local resources removed without asking | The role pull request gets no CI run | Leave the tests to the final pull request | - | User |
| 3 | 2026-12-23 | A missing, empty or blank `type` makes a message unreadable; any non-blank value is accepted | The story asks for a present, valid property and a moved-back message keeps its type | Compare it with the type of the endpoint | Change the check in `Read` | Orchestrator |
| 4 | 2026-12-23 | The number of an attempt span follows the retries used, so it repeats after a database wait | The wait does not use a retry | A separate attempt counter | Add a counter in `ProcessAsync` | Orchestrator |

## Deviations from the plan

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
