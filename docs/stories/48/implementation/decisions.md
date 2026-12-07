# Decisions · 48 · Reliable messaging over RabbitMQ

Decisions taken during implementation. Taken alone means the orchestrator decided under
the escalation policy. Add a row before acting on the decision.

| # | Date | Decision | Why | Alternative discarded | How to undo | Taken by |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 2026-12-07 | Contract in `contract.md`; two role branches (`be`, `iac`) in parallel; integration and deployment tests run locally | Approved at intake | Leave tests to the final pull request CI | New approval | User |
| 2 | 2026-12-07 | `docker-compose.prod.yml` (manual deployment) is not changed | The plan names only the local and testing Compose files, and the API works without a broker | Add RabbitMQ there too | Add the service later | Orchestrator |
| 3 | 2026-12-07 | Compose files require `RABBITMQ_PASSWORD`, and `install.sh` stops with a clear message when it is missing | Same pattern as the other secrets; avoids creating the broker volume with an empty password | Default to an empty password | Change the interpolation | Orchestrator |
| 4 | 2026-12-07 | Broker user `happymeal`, configuration section `Messaging`, command argument `resend-recipes` | Both role branches need the same names | Decide in each branch | Rename in both places | Orchestrator |
| 5 | 2026-12-07 | Enable the `rabbitmq_shovel` and `rabbitmq_shovel_management` plugins | The panel needs them to move a message back to its queue, which the plan requires | Republish the message by hand | Remove the plugins | Orchestrator |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
