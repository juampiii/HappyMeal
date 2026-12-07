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
| 6 | 2026-12-07 | Publishing returns Published, TemporaryFailure or PermanentFailure; 16 MiB body limit (RabbitMQ default); 10 s publish timeout, one publish at a time, own reconnection | The caller must handle both failures; simplest way to recover from a blocked broker | Exceptions, configurable limit or client auto-recovery | Edit `RabbitMqMessagePublisher` | Orchestrator |
| 7 | 2026-12-07 | `RabbitMQ.Client` 7.3.0 and `Testcontainers.RabbitMq` 4.15.0 | Latest stable, consistent with the solution | Older versions | Edit the project files | Orchestrator |
| 8 | 2026-12-07 | RabbitMQ is told its memory is 512 MB, so it holds back publishers at about 307 MB. The value changes together with `mem_limit` | Without it the broker sees the host memory and is killed at the container limit instead of holding publishers, which the plan expects | An absolute watermark in an installed config file | Remove the line from `command` in both Compose files | Orchestrator |
| 9 | 2026-12-07 | Image `rabbitmq:4.4.1-management-alpine`; plugins enabled and memory set in the service `command` | The server installs only the Compose file | A mounted config file | Change the Compose files (a volume may not accept a downgrade) | Orchestrator |
| 10 | 2026-12-07 | RabbitMQ is the last, optional step of the deployment, with a time-limited pull and a wait of about 120 s | It cannot delay or block the other services | Before the recognizer, or a longer wait (the deploy job limit is 15 minutes) | Edit the end of `happymeal-deploy` | Orchestrator |
| 11 | 2026-12-07 | `Happymeal.Messaging` references `Microsoft.EntityFrameworkCore.Relational` and `Microsoft.Extensions.Hosting.Abstractions` | The agreed EF Core inbox and hosted consumer need them, and the solution already uses both, so they are not new dependencies | A separate inbox project | Remove the consumer and inbox code | Orchestrator |
| 12 | 2026-12-07 | The inbox is the table `InboxMessages` keyed on message id and queue, added by each service with `modelBuilder.AddInbox()` | Two consumers can share one database | Key on message id only | Edit before any service creates its migration | Orchestrator |
| 13 | 2026-12-07 | Retries run inside the consumer, one message at a time, with waits of 2, 4, 8, 16 and 32 s. A failing message holds its queue for about 62 s, and a consumer database outage longer than that sends messages to the failed queue | The contract has no delay queues, and a moved-back message gets fresh retries | Delay queues (needs a contract change) or longer waits | Edit `RabbitMqConsumer` or `Messaging:RetryBaseDelay` | Orchestrator |
| 14 | 2026-12-07 | The counter is `Recipe.ChangeCounter` (message field `version`); existing recipes start at 1; every accepted update grows it, also with identical content | An accepted update already raises the updated event, and a higher version with the same content is harmless | Compare contents and skip identical updates | Add the comparison in `Recipe.Update` | Orchestrator |
| 15 | 2026-12-07 | `Messaging:RetryBaseDelay` must be between 0 and 20 s or a consuming host does not start | A wrong value is visible, and the waits stay under the broker consumer timeout | Clamp silently | Remove the validation | Orchestrator |
| 16 | 2026-12-07 | A temporary publish failure is `ErrorType.Unavailable`, which the domain event dispatcher now preserves; the outbox keeps such a message with no attempt used and retries after `Outbox:ClaimTimeout` (1 minute) | No new type, column or setting | A `NextAttemptOn` column with backoff | Edit `OutboxDispatcher` | Orchestrator |
| 17 | 2026-12-07 | The outbox claims never-claimed messages first, so publication order is not preserved | A backlog must not hold back new work; the current state is published with its version | Strict order by date | Edit `ClaimBatchAsync` | Orchestrator |
| 18 | 2026-12-07 | A message that can never be sent (too large, or the recipe no longer exists) is set aside on the first try with the reason | Retrying cannot work | Use the 5 attempts | Remove the branch in `OutboxDispatcher` | Orchestrator |
| 19 | 2026-12-07 | A resend is a new domain event `RecipeResendRequestedDomainEvent` written to the outbox, with the same `recipe.changed` message; the command does not migrate or seed | It must not touch recipe rows or log false updates | Reuse the updated event | Remove the event and resender after pending rows are processed | Orchestrator |
| 20 | 2026-12-07 | The publisher reads each recipe in one repeatable read transaction; the test database reset retries on deadlock | Two versions must not mix in one message | A single joined query | Edit `ReadSnapshotAsync`; revert 736bb29 | Orchestrator |
| 21 | 2026-12-07 | The messaging guide is `deploy/messaging.md`, in Spanish like the other deployment guides; ADR 0003 and the roadmap note are in English and Spanish as their files already are | Keeps the guide next to the documents the owner already uses | English guide | Translate the file | Orchestrator |
| 22 | 2026-12-07 | Domain events are handled inside the transaction of the change; their handlers never save the context (it throws if they try). Replaces decisions 17 to 20 where they describe domain events in the outbox | The owner's design: the outbox is for what leaves the service | Keep domain events in the outbox | Revert the redesign commits | User |
| 23 | 2026-12-07 | The outbox stores only integration events, as they were at the time of the change, and moves with its dispatcher to `Happymeal.Messaging` | Every service gets the failure behaviour without building it again | Read the current state when dispatching; keep the outbox in the API | Revert the redesign commits | User |
| 24 | 2026-12-07 | `IIntegrationEvent` in `Happymeal.Common` declares message type and schema version; `RecipeChanged` is renamed `RecipeChangedIntegrationEvent` | The compiler protects what can be published | Empty marker; free `object` body | Revert the redesign commits | User |
| 25 | 2026-12-07 | A real correlation id: one per HTTP request, inherited when consuming, one per resend run, through `ICorrelationContext`, and present in the logs. No causation id | Follows one action across services | A new random id per outbox row | Revert the redesign commits | User |
| 26 | 2026-12-07 | A migration closes the pending domain event rows. Purging old outbox and inbox rows is out of this story | There is no real data yet | Convert pending rows; add purging now | Add purging later | User |

## Deviations from the plan

Changes to the agreed plan. The plan itself is not edited. This table is the single
record of deviations: the wrap-up copies it into the closing of the plan, so fill it
as deviations appear.

| Plan step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 3 | When dispatching an event, read the current recipe state and publish it | The message is built when the change is saved, in its transaction | Owner's redesign during review of the pull request |
| 2, 3 | The library covers publishing, consuming and the inbox; the outbox stays in the recipe book | The outbox and its dispatcher are part of the library | Owner's redesign during review of the pull request |
