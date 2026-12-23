# 60 · Improve failure handling in the RabbitMQ consumer

**Work item:** [60](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/60) (Bug). Story: [story.en.md](story.en.md)
**Plan date:** 2026-12-23
**Plan status:** Agreed
**Story status:** Delivered and deployed to `testing`; partially verified (the consumers on the server were not checked)
**Last review:** 2026-12-23 (closing)
**Origin:** Plan written before the work

## 1. Objective

The message consumer of `Happymeal.Messaging` handles every failure in the same way: 5
retries, then the `<queue>.failed` queue. A message that can never be read holds its queue for
about a minute, and a database outage longer than that sends valid messages to `.failed`, to be
moved back by hand. The consumer will tell the two cases apart.

An unreadable message will go to `.failed` at once. While the consumer database cannot be
reached, the message will wait, unacknowledged, without using retries. Any other failure stays
as today. Alerts, a clean-up job for old outbox and inbox rows, publishing the library and
outages other than an unreachable database are out of scope.

## 2. Context

- `RabbitMqConsumer` (in `Happymeal-BE/Shared/Messaging/Consuming/`) reads the message inside
  each attempt, so a reading error is retried like any other.
- Only MenuPlanning consumes messages (`recipe.published` and `recipe.hidden`). It registers
  its context with `EnableRetryOnFailure`.
- With that option and the Npgsql version of the project (10.0.3), one call to
  `Database.CanConnectAsync()` took between 56 and 163 seconds to return `false` against an
  unreachable server (measured on 2026-12-23: closed port, unknown host, and a server that
  accepts the connection and never answers). With a time limit of 5 seconds on the call, it
  ended after 5 seconds, or after 15 in the last case.
- `testing.yml` runs on pull requests into `develop` only. The pull request of the
  implementation into the story branch gets no CI run.

### Impact on what is deployed

Merging into `develop` deploys to `testing`. MenuPlanning gets the new behaviour with no new
settings and no change in queues, exchanges, messages or database schema. Messages that are
already in `.failed` are not touched. Two behaviours change for a running system:

- A message without the `type` property is accepted today and will go to `.failed`. The
  publisher of the project always sets it.
- Any reason why the database cannot be reached, a wrong password included, makes the consumer
  wait with no limit, with one warning in the log. Messages build up in *Ready*.

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| Each database check has a time limit of 5 seconds, and an expired check counts as unreachable. The consumer waits 5 seconds before the next one | Without a limit, a check takes one to three minutes | Call `CanConnectAsync()` without a limit: recovery is detected late |
| Unreadable means: invalid JSON, a value of the wrong type, or a missing or invalid `message_id`, `type`, `correlation_id` or `schema-version` | It is what the consumer needs to process a message | Validate the fields of the body too: it reaches into the contracts. A body that only lacks fields still reaches the handler, as today |
| The database is checked only after an attempt fails | A working consumer pays nothing for it | Check before each attempt |
| A failure counts as a retry when the database answers the check, even if it was down during the attempt | The check is the only test of the cause | Classify database exceptions: fragile |
| Acceptance is shown with integration tests. After the deployment, only check that MenuPlanning consumes its queues again | An outage on the server adds risk and shows nothing the test does not | Stop PostgreSQL on the server by hand |

The time limit, the definition of unreadable and the place of verification were confirmed by
the owner on 2026-12-23; the other two follow the description of the story.

## 4. Overview of the steps

| Step | What we will do | Expected result |
| --- | --- | --- |
| 1 · Move unreadable messages to `.failed` without retries | Read the message once, before the retry loop | An unreadable message is in `.failed` at once and the next one is processed |
| 2 · Wait for the consumer database without using retries | Check the database before counting a failure | An outage of any length leaves no valid message in `.failed` |
| 3 · Document the new behaviour in ADR 0003 and the operating guide | Update the decision record, the guide and the code comment | The documents describe what the consumer does |

```mermaid
flowchart TD
    P1["1. Unreadable messages without retries"] --> P2["2. Wait for the database"]
    P2 --> P3["3. Document the behaviour"]
```

Steps 1 and 2 change the same method, so they are done one after the other.

## 5. Description of the steps

### Step 1 · Move unreadable messages to `.failed` without retries

**What we want**

A message that can never work stops holding its queue.

**What we will do**

- In `RabbitMqConsumer`, call `Read` once in `ProcessAsync`, before the retry loop, and pass
  the result to the attempts.
- Treat any exception of `Read` as unreadable, and require `type`.
- Log an error, publish the message to `.failed` with its body and properties as they arrived,
  and only then acknowledge it. Mark the handling span as an error, without attempt spans.
- Extend `Consumer_WhenTheBodyCannotBeRead_...` in `ConsumingTests.cs`.

**How we know it is done**

- An unreadable message reaches `.failed` with its original body and properties, without any
  retry wait and without reaching the handler.
- A message without `type` does the same.
- The next message in the queue is processed without waiting for retries of the first.

**What this step leaves**

The changes in the consumer and its tests.

### Step 2 · Wait for the consumer database without using retries

**What we want**

A database outage costs time, not messages.

**What we will do**

- When an attempt fails, call `CanConnectAsync()` on the consumer context, with a time limit of
  5 seconds, before counting the failure, also after the last retry.
- While it is unreachable, keep the message unacknowledged and check again after 5 seconds.
  Then process it again with the retries it had used.
- Log one warning, with the failure, when the wait starts and one message when it ends. The
  retry warning is not logged for a failure that starts a wait.
- Add an integration test that stops and starts PostgreSQL for longer than all the retries
  take. The test container gets a fixed port, as the RabbitMQ one has, so that the address
  survives the restart.

**What you need to understand**

An attempt already retries transient database errors itself (`EnableRetryOnFailure`), so during
an outage the first attempt can take up to `Messaging:HandlerTimeout` (30 seconds) before the
wait starts.

**How we know it is done**

- With the database down for longer than all the retries take, no valid message reaches
  `.failed`.
- When it is back, the pending message is processed without manual steps and its effect is
  applied once.
- A message that fails for another reason still gets 5 retries and then goes to `.failed`.
- Stopping the service during the wait leaves the message in its queue.
- The log shows the start and the end of the wait, without one line per check.
- The tests of retries, time limit, broker restart and host shutdown still pass.

**If something fails**

The integration tests need Docker. Ask the owner before running them.

**What this step leaves**

The changes in the consumer, the test fixture and the tests.

### Step 3 · Document the new behaviour in ADR 0003 and the operating guide

**What we want**

Whoever operates or changes the consumer knows what it does and why.

**What we will do**

- ADR 0003 (English): the three situations, the time limit of the check, and the new
  consequences and limits.
- ADR 0003: why the project has its own library (to learn RabbitMQ without third-party
  messaging libraries, and to turn it into a reusable NuGet package later).
- ADR 0003: why the automatic recovery of the client is disabled (in an experiment, it did not
  register the consumer again after its queue was deleted and created again; the reconnection
  loop covers that case).
- ADR 0003 and `MessagingOptions.cs`: since RabbitMQ 4.3 the 30-minute acknowledgement timeout
  only applies to quorum queues, and these queues are classic. The configured limits stay.
- `Happymeal-BE/deploy/messaging.md` (Spanish, as today): what goes to `.failed`, what waits,
  and what the log shows during an outage.
- Publish the updated ADR to its wiki page at the closing of the story, after confirmation.

**How we know it is done**

- The ADR, its wiki page and the guide describe the behaviour of steps 1 and 2, and no text
  still says that a long database outage sends messages to `.failed`.

**What this step leaves**

The updated documents.

## 6. Story closing

### Final result

The consumer of `Happymeal.Messaging` tells a bad message from an unreachable database. An
unreadable message goes to `.failed` at once. While the consumer database cannot be reached the
message waits without using retries. Any other failure behaves as before. Merged into `develop`
and deployed to `testing` on 2026-12-23 (commit `cf66600`). The result is partial until somebody
checks the consumers on the server.

### Changes with respect to the original plan

| Step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 2 | Check the database with `CanConnectAsync()` | `SELECT 1` on the connection of the consumer context, outside the message trace | In a real outage `CanConnectAsync()` wrote one EF Core line per check |

### Validation performed

- Release build with code style, and on commit `a641525`: unit tests 292 (RecipeBook) and 95
  (MenuPlanning), integration tests 225 and 122, all passing.
- CI of [the final pull request](https://github.com/juampiii/HappyMeal/pull/104): `test` passed.
- Deployment 8791060482 of `cf66600` to `testing`: `success`; `/` answered 200 and
  `/api/recipes` answered 401.
- Not verified: that `menuplanning.recipe-published` and `menuplanning.recipe-hidden` have a
  consumer on the server, and the behaviour on the server during an outage (the plan leaves it to
  the integration tests).

### Pending work and limitations

- Check in the RabbitMQ panel that both `menuplanning` queues have at least 1 consumer.
- The 5-second limit of a database check is not a hard cut: against a server that accepts the
  connection and never answers, a check lasts about 15 seconds. No test covers the limit.
- The fields of the body are not validated: an explicit `null` or a number written as text
  reaches the handler.
- Any reason why the database cannot be reached, a wrong password included, makes the consumer
  wait with no limit and no alert. Alerts stay out of scope.
- Decisions taken during the implementation: [decisions.md](implementation/decisions.md).

## 7. Final technical reference

- Consumer: `Happymeal-BE/Shared/Messaging/Consuming/RabbitMqConsumer.cs`.
- Tests: `Happymeal-BE/RecipeBook/tests/Integration/Messaging/ConsumingTests.cs`.
- Settings, secrets, queues, exchanges, message contracts and database schema: no changes.
- Guides: [ADR 0003](../../adr/0003-reliable-messaging.md) and
  [messaging.md](../../../Happymeal-BE/deploy/messaging.md).
- Pull requests: [#102](https://github.com/juampiii/HappyMeal/pull/102) and
  [#104](https://github.com/juampiii/HappyMeal/pull/104).

## 8. Keywords

RabbitMQ, messaging, consumer, retries, failed-message queue, database outage, MenuPlanning,
ADR 0003.
