# ADR 0003 · Reliable messaging over RabbitMQ

- **Date:** 2026-12-07
- **Status:** Accepted. Deployed to `testing` and verified on 2026-12-08.
- **Story:** [48](../stories/48/README.md)
- **Operating guide (Spanish):** [Happymeal-BE/deploy/messaging.md](../../Happymeal-BE/deploy/messaging.md)

## Context

Menu planning and the shopping list will be separate services that need to know the recipes.
Before this story the recipe book stored its domain events in an outbox and delivered them to
handlers inside the API, so nothing left it. The services need a way to exchange information
that survives outages and failures without putting the recipe book or its data at risk.

It runs in the homelab (2 cores, 8 GB RAM). No consumer was deployed with this story; the first one,
`MenuPlanning`, came with [story 38](../stories/38/README.md) ([ADR 0004](0004-menu-planning-service.md)).

## Options considered

| Topic | Chosen | Discarded, and why |
| --- | --- | --- |
| Library | Own `Happymeal.Messaging` over `RabbitMQ.Client`, contracts in `Happymeal.Contracts` | MassTransit or Wolverine: rejected for now |
| Domain events | Handled inside the transaction of the change | Kept in the outbox and delivered later: the outbox is for what leaves the service |
| Outbox | Part of `Happymeal.Messaging`, holding integration events only | Kept in the API: every service would build the failure behaviour again |
| When the message is built | When the change is saved | Reading the current recipe when it is dispatched: the outbox keeps each event as it was at the time of the change, so what is published is what happened, the dispatcher does not read the data of the service and the outbox can live in the library |
| Which changes are sent | `recipe.published` when a recipe is published and `recipe.hidden` when a published one is hidden | Drafts published too: the menu planner only offers published recipes, so every consumer would receive and filter what it cannot use. A single `recipe.changed` with a status: a published recipe cannot be edited, so only two things can happen to it, and each consumer would have to read the status to tell them apart |
| Message content | A trimmed recipe state when published; id, household and version when hidden | A notification with id and version plus an internal endpoint (the roadmap): needs accesses nobody would use yet. The full recipe: size is not bounded |
| Message size | One recipe per message, never truncated | Grouping or truncating: in another project of the owner, grouped messages grew until they were cut off |
| Ordering | A per-recipe change counter | The recipe `Version` (does not change on edits) or the date |
| Initial load | A command that sends every published recipe again | A list endpoint: one more access to protect |
| Failed messages | The RabbitMQ panel, through an SSH tunnel | Own commands to list and retry |
| Backups | None for RabbitMQ | Backing up its volume: it only holds copies of data that is in PostgreSQL |

## Decisions

### Domain events and integration events

- A **domain event** stays inside its service. Its handlers run before the save, inside the
  transaction of the change, and what they add or change is saved with it. They never save:
  the context throws if they try. The guard does not cover `ExecuteUpdate` or raw SQL, which
  handlers must not use either.
- A handler that fails stops the change: `SaveEntitiesAsync` returns the error
  (`Result<bool>`) and the change tracker is cleared, so nothing half-written is saved.
- An **integration event** leaves the service. It implements `IIntegrationEvent`
  (`Happymeal.Common`), which declares its message type and schema version. The outbox, the
  publisher and the consumers only accept such types. The recipe ones are
  `RecipePublishedIntegrationEvent` and `RecipeHiddenIntegrationEvent` (`Happymeal.Contracts`),
  sent as `recipe.published` and `recipe.hidden`.
- A domain event handler of the recipe book turns each publication, and each hiding of a
  published recipe, into its integration event. The message is built from the aggregate that is
  about to be saved, so it holds the recipe as that change left it. Creating or editing a draft,
  hiding a draft and publishing or hiding again send nothing.

### Outbox and publishing

- The outbox (table `OutboxMessages`) and its dispatcher belong to `Happymeal.Messaging`. A
  service adds the table to its model and the event to the outbox, and the next save stores it
  with the change. The dispatcher claims rows with SQL written for PostgreSQL, so several
  instances can share a database.
- It stores only integration events, already serialized. Publication order is not preserved:
  messages never tried go first.
- The publisher sends persistent messages, one at a time, and waits at most 10 seconds for the
  broker confirmation.
- A **temporary** failure (no broker, no confirmation, messaging not configured) uses no
  attempt: the message stays pending and is retried after about `Outbox:ClaimTimeout`
  (1 minute), with no limit.
- A message that **can never be sent** (body over 16 MiB, or a row that is not an integration
  event) is set aside on the first try with the reason. An unexpected publishing error is
  retried and set aside after `Outbox:MaxAttempts` (5).
- A message that no queue is bound to is accepted and discarded by the broker.
- A migration closed, as set aside, the domain event rows still pending from the earlier
  design. They are never published.

### Correlation

- A correlation id follows one action: one per HTTP request, one per resend run, and a
  consumer takes the one of the message it handles, also for what it adds to its own outbox.
  `ICorrelationContext` gives it, the message carries it as `correlation_id`, and the logs of
  the API and of the library include it.
- The API does not take it from the HTTP request or return it. There is no causation id.

### Trace context

Added by [story 58](../stories/58/README.md). It is additive: nothing above changes.

- The outbox row has an optional column `TraceParent` (`varchar(55)`, W3C `traceparent` format). `EfOutbox`
  stores in it the context of the current activity when it adds the event, also when the trace is not sampled,
  so the flag travels. A row added without an activity, and every row that existed before the migration, has no
  value and is published without a trace.
- The dispatcher publishes inside a span of the source `Happymeal.Messaging`, a child of the stored context, and
  sends the context of that span as the AMQP header `traceparent`. A message without the header is valid.
  `correlation_id` and `schema-version` do not change.

### Consuming

- A queue per consumer, one message at a time, manual acknowledgement.
- The consumer records each processed message in its own PostgreSQL (**inbox**, table
  `InboxMessages`, keyed on message id and queue) in the same transaction as its effect, because
  RabbitMQ can deliver a message more than once. Effects outside that database are not covered.
- A failing message is retried 5 times, after 2, 4, 8, 16 and 32 seconds, and then moved to the
  failed-message queue. A message moved back to its queue gets all the retries again.
- `Messaging:RetryBaseDelay` (default 2 seconds) must be between 0 and 20 seconds, or a
  consuming host does not start.
- Each attempt has a time limit, `Messaging:HandlerTimeout` (default 30 seconds), one per
  service. When it passes, the token of the handler is cancelled, the transaction (effect and
  inbox entry) is rolled back and the attempt counts as failed, also when the handler returns
  normally afterwards. It must be more than 0 and at most 3 minutes, or a consuming host does not
  start: six attempts and the longest waits then stay under the 30 minutes after which RabbitMQ
  gives up on a consumer that has not acknowledged a message. Cancellation is cooperative: a
  handler that ignores the token is not interrupted, and it can hold its queue beyond the limit.
- The connection is opened again by itself when it is lost.
- A message with a readable `traceparent` header is handled inside one span of the source
  `Happymeal.Messaging`, a child of the publishing span, with one child span for each attempt. A failed
  attempt is an error span, and so is the handling span when the message is moved to the failed-message
  queue. A message delivered again (a redelivery, or one moved back to its queue, which keeps its headers)
  gets a new handling span, a child of the same publishing span, so a late or retried message stays in
  the trace of its publication. A message without the header, or with one that cannot be read, is handled
  without any span and without an error. Tracing does not change acknowledgements, retries or the inbox.
- No sagas, request-response or scheduled messages.

### Resending

`resend-recipes`, an argument of the API image, adds one outbox message per published recipe,
`recipe.published` when it is visible and `recipe.hidden` when it was hidden, skips drafts, and
exits without starting the web server. It reads the recipes in one repeatable read transaction,
changes none and raises no domain event. The running API publishes the messages. It is run after
the consumer has started.

### Deployment

- RabbitMQ runs as the `rabbitmq` container, with a volume, a fixed host name and a 512 MB
  limit. The broker is told that limit, so it holds publishers back instead of being killed.
- The messaging port is not published on the server. The panel is published on `127.0.0.1` only,
  with the shovel plugins, which let it move messages between queues.
- The API does not depend on it. Without a broker or without `Messaging:Host` it starts, passes
  `/health` and keeps the changes in the outbox. A RabbitMQ failure leaves the API deployed.
- The user `happymeal` takes its password from `RABBITMQ_PASSWORD`, only when the volume is
  empty.

## Contract

Changing it needs the owner's agreement. Fields are only added.

### Topology and properties

| Element | Value |
| --- | --- |
| Exchange | `happymeal.events`, `topic`, durable |
| Routing key | The message type: `recipe.published` or `recipe.hidden` |
| Consumer queue | `<service>.recipe-published` and `<service>.recipe-hidden`, durable |
| Failed-message queue | `<queue>.failed`, durable |
| `message_id` | Id of the outbox message |
| `type` | `recipe.published` or `recipe.hidden` |
| `correlation_id` | Correlation id of the action that caused the message |
| `content_type` | `application/json` |
| `delivery_mode` | Persistent |
| Header `schema-version` | `1` |
| Header `traceparent` (optional) | W3C trace context of the publishing span. Absent when the row has no context |

### Body (JSON, camelCase)

| Field | Type | In | Meaning |
| --- | --- | --- | --- |
| `recipeId` | uuid | Both | |
| `householdId` | uuid | Both | |
| `version` | integer | Both | Change counter of the recipe. Grows with every change. Not `Recipe.Version` |
| `name` | string | Published | |
| `servings` | integer or `null` | Published | |
| `tags` | string[] | Published | |
| `ingredients` | object[] | Published | `position`, `name`, `quantity` (number or `null`), `unit` (unit code or `null`), `remark` (string or `null`) |

There are no steps and no description.

### Consumer rule

Order is not guaranteed and each type has its own queue, so `recipe.hidden` may arrive before
`recipe.published`. For each recipe, keep the highest `version` applied across both messages and
ignore only a message **strictly lower**. Remember a hidden recipe even when it was never seen.
Applying the same version again is harmless, so a resend also repairs damaged data. Each
consumer applies this rule in its handler; the library does not.

## Consequences and limits

- A consumer processes a message without calling the API. If a service needs steps or
  description, its frontend reads them with the user session.
- A consumer receives nothing published before its queue existed: it needs a resend.
- Consumers know nothing about drafts.
- A failing message holds its queue for about a minute, plus what its attempts take. A consumer database outage longer than
  that sends messages to the failed-message queue, to be moved back by hand.
- Nothing warns about failed or set-aside messages: the owner has to look. A set-aside row
  counts as processed, so no pending rows does not mean that everything was published.
- Old outbox and inbox rows are not purged.
- Losing the RabbitMQ volume loses its queues, failed messages included. A resend rebuilds the
  current state of the published recipes.
- No consumer was deployed with this story: reception was shown by integration tests. Since story 38
  `MenuPlanning` consumes both messages on the server.
- The manual `docker-compose.prod.yml` does not include RabbitMQ: changes stay in the outbox in
  a deployment made with it.
