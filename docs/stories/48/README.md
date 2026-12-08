# 48 · Deploy several services with reliable messaging over RabbitMQ

[Español](README.es.md)

**Story:** [Azure DevOps #48](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/48) · refined story: [story.en.md](story.en.md)
**Plan date:** 2026-12-07
**Plan status:** Agreed (2026-12-07)
**Story status:** Closed (2026-12-08); server checks left are listed in section 6
**Last review:** 2026-12-08
**Origin:** Plan made before the work

## 1. Objective

Menu planning and the shopping list will be separate services that need to know the
recipes. Today the recipe book events never leave the API. The goal is a common,
reliable way to exchange information without putting the recipe book or its data at
risk.

RabbitMQ will be deployed on the server, the recipe book will publish every recipe
change, and a common library will handle publishing, consuming and failures. No
consumer is deployed yet: reception is shown by integration tests. Household members
notice no change. The menu service, automatic alerts and use of the library by the
recognizer are out of scope.

## 2. Context

- The recipe book already has an **outbox**: each change stores an event in the same
  transaction as the data, and `OutboxDispatcher` delivers it to handlers inside the
  API. There are four events: created, updated, published and hidden (logical delete).
- The dispatcher sets a message aside after 5 attempts, one every 2 seconds. Publishing
  to RabbitMQ that way, an outage of about 10 seconds would leave changes unsent.
- The `Version` field of a recipe does not change on edits, so it cannot order
  messages.
- The [roadmap](../roadmap/README.md) already chose an own library over
  `RabbitMQ.Client`. Per [story 45](../45/README.md), household membership is not
  replicated by messages: it travels in the session token.

### Impact on what is deployed

- The server gets a `rabbitmq` container with a volume and a new password in
  `/etc/happymeal/runtime.env`. The owner must add it and run `install.sh` again as
  administrator **before** merging into `develop` (steps 1 and 5).
- The API still starts, answers and passes `/health` without RabbitMQ or without its
  configuration. Changes stay pending in the outbox.
- A migration adds a counter to existing recipes. No data is deleted.

## 3. Starting decisions

| Decision | Reason | Alternative considered |
| --- | --- | --- |
| The message carries a trimmed recipe state: id, household, version, status, name, servings, tags and ingredients. No steps or description. | The consumer does not depend on the API to process it, and no internal endpoints or keys are needed. Contract and size stay bounded; adding a field is easy. | Light notification (id, household, version) plus an internal endpoint, which was the roadmap decision: it needs accesses nobody will use yet. Full recipe: in another project of the owner, messages with content, grouped in bulk, grew until they were cut off. |
| If another service needs steps and description, its frontend reads them with the user session | Recipe detail already exists, also for hidden recipes | Publish them in the message |
| One recipe per message, never bulk and never truncated. A message that cannot be sent is set aside visibly. | Avoids the problem above and an impossible send retried for ever | Group or truncate |
| Drafts are published too, with their status | Each consumer decides what it needs | Publish only published recipes |
| New per-recipe counter that grows with every change | Lets a consumer ignore a message older than what it applied | Use `Version` (never changes) or the date |
| Include the command that resends all recipes | A later consumer needs them, also to rebuild its data. Cheap and exposes nothing. | Drop the optional rule; a list endpoint |
| Own `Happymeal.Messaging` library over `RabbitMQ.Client`, contracts in `Happymeal.Contracts`; consumers use an **inbox** in their Postgres | Earlier roadmap decision | MassTransit or Wolverine, rejected for now |
| Failed messages are handled in the RabbitMQ panel, reachable only through an SSH tunnel | Already built, works for any service and shows queues piling up | Own commands to list and retry |
| RabbitMQ is not backed up | It only holds copies; Postgres is the source and the resend command rebuilds them. A failed message lost with the volume is recovered by resending. | Back up the broker volume |
| A RabbitMQ failure does not block the API deployment or start | The recipe book must work without messaging | Make the API depend on the broker |
| The RabbitMQ container is limited to 512 MB | Leaves room over its idle use and is affordable on an 8 GB server. Near the limit it holds back publishers and changes wait in the outbox. | 256 MB: the hold would trigger near idle use. 1 GB: adds nothing at this load. |

The owner confirms that the server allows the SSH tunnel to the panel.

## 4. Steps overview

| Step | What we will do | Expected outcome |
| --- | --- | --- |
| 1 · Add RabbitMQ to the deployment with a private panel | Container, volume, password, deployment scripts and their tests | The deployment starts RabbitMQ and the panel is reachable only through an SSH tunnel |
| 2 · Build the `Happymeal.Messaging` library | Confirmed publishing, consuming with retries, inbox and failed-message queue | Tests show nothing is lost, no double effect and a failure does not block |
| 3 · Publish recipe changes to RabbitMQ | Contract, version counter and publishing from the outbox | A test consumer receives creations, changes and deletions, also after an outage |
| 4 · Add the command that resends existing recipes | Console command that queues them in the outbox | A new consumer receives every recipe |
| 5 · Deploy and document how to operate messaging | Install, deploy, verify and write the guides | RabbitMQ runs on the server and there is a procedure to retry failed messages |

```mermaid
flowchart TD
    P1["1. Add RabbitMQ to the deployment"] --> P5["5. Deploy and document"]
    P2["2. Build the library"] --> P3["3. Publish recipe changes"]
    P3 --> P4["4. Add the resend command"]
    P4 --> P5
```

## 5. Step descriptions

### Step 1 · Add RabbitMQ to the deployment with a private panel

**What we want to achieve**

Have the broker locally and on the server without exposing anything to the internet.

**What we will do**

- Add `rabbitmq` (image with the panel) to `docker-compose.yml` and
  `deploy/compose.testing.yml`: volume, fixed `hostname`, 512 MB limit and health check.
  Panel port on `127.0.0.1` only; messaging port on the Compose network only (locally,
  also on `127.0.0.1`).
- Create an own user with the password from `runtime.env`.
- Make `happymeal-deploy` start and check it without blocking the API on failure, as
  with the recognizer. The API declares no dependency on it.
- Update `install.sh`, `test-deploy.sh`, `test-install.sh` and the `.env.example` files.

**What you need to understand**

RabbitMQ stores its data under the name of the host it runs on. Without a fixed
`hostname`, recreating the container would start it empty. An **SSH tunnel** opens a
port on your PC that reaches the server panel through the SSH connection.

**How we will check it is finished**

- Deployment tests cover a healthy RabbitMQ and one that does not start (the API stays
  deployed).
- Locally, a message is still in its queue after recreating the container.
- The panel answers on `127.0.0.1` and no RabbitMQ port is on other interfaces.
- Idle memory use is measured and well within 512 MB; otherwise a new limit is agreed.

**If something fails**

The initial user and password are only created with an empty volume: changing
`runtime.env` later does not change the password.

**Result of this step**

Changes in the Compose files and in `Happymeal-BE/deploy/`.

### Step 2 · Build the `Happymeal.Messaging` library

**What we want to achieve**

A service gets the failure behavior without building it again.

**What we will do**

- Publish persistent messages, waiting for the broker confirmation, with id, type,
  schema version and correlation headers.
- Consume with manual acknowledgement, durable queues and an EF Core inbox: the message
  and its effect are saved in the same transaction.
- Retry 5 times with growing waits, then send to the failed-message queue.
- Reconnect by itself when the broker returns.
- Tell a temporary failure (broker down) from a message that can never be sent (for
  example, over the size limit).
- Add RabbitMQ with Testcontainers to the integration tests and the project to the
  `Dockerfile`.
- No sagas, request-response or scheduled messages.

**What you need to understand**

A queue exists from the first time its consumer starts. From then on it keeps messages
even if the consumer is down. Before that it receives nothing, which is why step 4
exists. The **inbox** is a table of already processed ids: RabbitMQ can deliver a
message more than once.

**How we will check it is finished**

Integration tests showing: delivery after the consumer was down; a second delivery has
no effect; a message that always fails ends in the failed-message queue, later ones are
processed and, moved back to its queue, it is processed; recovery after stopping and
starting the broker; a too large message rejected as a permanent failure.

**Result of this step**

`Happymeal-BE/src/Happymeal.Messaging` and its tests.

### Step 3 · Publish recipe changes to RabbitMQ

**What we want to achieve**

Every creation, change, publication and deletion reaches whoever subscribed.

**What we will do**

- Define the recipe message in `Happymeal.Contracts` (fields are only added).
- Add the version counter to the recipe, with its migration.
- When dispatching an event, read the current recipe state (without the household
  filter, as there is no user request) and publish it.
- Change the dispatcher so a broker outage does not use up attempts: changes wait in the
  outbox with no limit. A message that cannot be sent is set aside and recorded.

**What you need to understand**

Because the current state is published, two changes in a row can produce two messages
with the same content. That is fine: the consumer ignores anything older than what it
already has.

**How we will check it is finished**

- A test consumer receives the creation, change, publication and deletion.
- With RabbitMQ stopped longer than what used to exhaust the attempts, the recipe book
  answers as usual and all changes arrive after it starts, with no intervention.
- The API starts and `/health` answers without a broker or messaging configuration.
- Existing recipes are kept after the migration.

**Result of this step**

`Happymeal-BE/src/Happymeal.Contracts`, the migration and the publisher in
`Happymeal.Infrastructure`.

### Step 4 · Add the command that resends existing recipes

**What we want to achieve**

A consumer added later, or with damaged data, receives every recipe.

**What we will do**

- Add to the API image a console command that queues one message per recipe in the
  outbox, hidden ones included, and exits. The running API publishes them.
- Document how to run it on the server, always after the consumer has started.

**How we will check it is finished**

- A test creates recipes before the consumer exists, runs the command and checks that
  all of them arrive, one per message.
- Running it twice changes nothing else in the consumer.

**Result of this step**

The command, its test and its section in the guide.

### Step 5 · Deploy and document how to operate messaging

**What we want to achieve**

Messaging running on the server and an owner able to operate it.

**What we will do**

- The owner adds the password, reinstalls with `install.sh`, and then the merge happens.
- Verify the deployment, the data and that no new port is reachable.
- Document: open the panel, find a failed message and move it back to its queue, review
  messages set aside in the outbox and resend recipes. Write a messaging ADR and update
  the roadmap with the chosen contract.

**How we will check it is finished**

- The deployment ends healthy with `rabbitmq` running and recipes intact.
- The owner opens the panel through the tunnel; it does not answer from the internet.
- Following the guide, a test message is moved from the failed-message queue back to its
  queue.

**If something fails**

Check the container logs and that the password in `runtime.env` is the one used when the
volume was created. The API can stay deployed: changes wait.

**Result of this step**

Guide in `Happymeal-BE/deploy/`, ADR in `docs/adr/` and updated roadmap.

## 6. Story closing

### Final result

Delivered and deployed to the homelab on **2026-12-08** (merge `88904e4`, one deployment
attempt). RabbitMQ runs next to the recipe book, which sends `recipe.published` and
`recipe.hidden`. No consumer is deployed yet. Pull requests:
[#69](https://github.com/juampiii/HappyMeal/pull/69),
[#70](https://github.com/juampiii/HappyMeal/pull/70),
[#71](https://github.com/juampiii/HappyMeal/pull/71) and
[#72](https://github.com/juampiii/HappyMeal/pull/72).

### Changes from the plan

| Step | Planned | Done | Reason |
| --- | --- | --- | --- |
| 3, 4 | Send every creation, change, publication and deletion as one recipe message, drafts included; resend every recipe | `recipe.published` on publication and `recipe.hidden` when a published recipe is hidden; drafts send nothing; the resend covers published recipes | A published recipe cannot be edited and the menu planner only offers published ones. This also narrows the story criterion about receiving every creation and change |
| 3 | Read the current recipe when the event is dispatched | The message is built when the change is saved, in its transaction | The outbox is for what leaves the service, as it was at the time |
| 3 | Domain events go through the outbox | Domain events are handled inside the transaction of the change; only integration events use the outbox | Same reason |
| 2, 3 | The outbox stays in the recipe book | The outbox and its dispatcher are part of `Happymeal.Messaging` | Every service gets the failure behaviour without building it again |
| 2 | No limit on how long a consumer works on a message | Each attempt has a limit, 30 s by default | A stuck handler must not hold its queue |
| 2 | One correlation header | The id follows one action across services and appears in the logs | Tracing |

### Validation

Verified:

- On the last code head: Release build with code style without errors, 231 unit and 174
  integration tests. CI ran on the final pull request branch and the `develop` deployment
  run succeeded.
- Deployment tests (`test-deploy.sh`, `test-install.sh`) in disposable containers.
- Locally, with the Docker images: drafts sent nothing, publishing and hiding sent their
  messages, and the resend sent one of each.
- After the deployment: the web answers `200`, `/api/recipes` answers `401`, and ports
  5672 and 15672 do not answer on the server address or the public name, checked from the
  home network.

Reported by the owner (2026-12-08): the `rabbitmq` container is healthy; publishing and
hiding a test recipe left both outbox rows processed without error; the panel opens
through the SSH tunnel and `happymeal.events` received both messages.

Not verified:

- The ports from outside the home network.
- Moving a message from a failed-message queue back to its queue on the server: no
  consumer is deployed, so there is no such queue. Integration tests cover it.
- That the recipes saved before the deployment are intact was not reported.
- A large outbox backlog not holding back new messages (no automated test).

### Pending work and limits

- With [work item 38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38), the
  first consumer: keep the highest `version` across both queues, remember a hidden recipe
  never seen, run `resend-recipes` once its queues exist, and rehearse the failed-message
  procedure on the server.
- Old outbox and inbox rows are never purged.
- Accepted limits: publication order is not preserved; a failing message holds its
  consumer queue while it is retried; the time limit is cooperative; RabbitMQ is not
  backed up.
- Minor: the publisher does not report a serialization error or an over-long type as
  permanent; disposing it may overlap a publish; if the dispatcher fails after publishing,
  that error line lacks the correlation id.

## 7. Final technical reference

| What | Where |
| --- | --- |
| Library | `Happymeal-BE/src/Happymeal.Messaging` |
| Message contracts | `Happymeal-BE/src/Happymeal.Contracts`; [contract](implementation/contract.md) |
| Publishing and resend | `Happymeal-BE/src/Happymeal.Infrastructure/IntegrationEvents` |
| Tables | `Happymeal.OutboxMessages`; each consumer adds `InboxMessages` |
| Settings | `Messaging:Host`, `Port`, `Username`, `Password`, `HandlerTimeout`, `RetryBaseDelay` |
| Secret | `RABBITMQ_PASSWORD`: password of the broker user `happymeal` (`/etc/happymeal/runtime.env`, local `.env`) |
| Deployment | [deploy guide](../../../Happymeal-BE/deploy/README.md) |
| Operation | [messaging guide](../../../Happymeal-BE/deploy/messaging.md) (Spanish) |
| Decision | [ADR 0003](../../adr/0003-reliable-messaging.md) |
| Run records | [decisions](implementation/decisions.md), [operations](implementation/operations.md) |

## 8. Keywords

RabbitMQ, messaging, outbox, inbox, integration events, failed-message queue,
deployment, recipes
