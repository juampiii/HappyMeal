# Contract · 48 · Reliable messaging over RabbitMQ

Approved by the owner at intake (2026-12-07). Changing it needs a new approval.
Fields are only added.

## Messages `recipe.published` and `recipe.hidden`

Changed with the owner's approval (2026-12-08): they replace the single `recipe.changed`.
A published recipe cannot be edited, so drafts are never sent.

| Message | When | Meaning |
| --- | --- | --- |
| `recipe.published` | A recipe is published | The recipe is available, with its final content |
| `recipe.hidden` | A **published** recipe is hidden | The recipe is no longer available |

Creating or editing a draft, hiding a draft and publishing or hiding again send nothing.

### Topology

| Element | Value |
| --- | --- |
| Exchange | `happymeal.events`, type `topic`, durable |
| Routing key | The message type |
| Consumer queue | `<service>.recipe-published` and `<service>.recipe-hidden`, durable |
| Failed-message queue | `<queue>.failed`, durable |

### Properties

| AMQP property | Value |
| --- | --- |
| `message_id` | Id of the outbox message (the inbox deduplicates on it) |
| `type` | `recipe.published` or `recipe.hidden` |
| `correlation_id` | Correlation id of the outbox message |
| `content_type` | `application/json` |
| `delivery_mode` | Persistent |
| Header `schema-version` | `1` |

### Body (JSON, camelCase)

| Field | Type | In | Notes |
| --- | --- | --- | --- |
| `recipeId` | uuid | Both | |
| `householdId` | uuid | Both | |
| `version` | integer | Both | Per-recipe counter that grows with every change. Not `Recipe.Version`. |
| `name` | string | Published | |
| `servings` | integer or null | Published | |
| `tags` | string[] | Published | |
| `ingredients` | object[] | Published | `position` (integer), `name` (string), `quantity` (number or null), `unit` (string or null, unit code), `remark` (string or null) |

No steps and no description. One recipe per message, never truncated.

### Consumer rule

Order is not guaranteed and each type has its own queue, so `recipe.hidden` may arrive
before `recipe.published`. For each recipe, keep the highest `version` applied across both
messages and ignore only a message **strictly lower**. Remember a hidden recipe even when
it was never seen. Applying the same version again is harmless.

## Configuration shared by the API and the deployment

| Configuration key | Environment variable of the API | Value in Compose |
| --- | --- | --- |
| `Messaging:Host` | `Messaging__Host` | `rabbitmq` |
| `Messaging:Port` | `Messaging__Port` | Optional, default `5672` |
| `Messaging:Username` | `Messaging__Username` | `happymeal` |
| `Messaging:Password` | `Messaging__Password` | `${RABBITMQ_PASSWORD}` |

Without `Messaging:Host` the API starts and answers as usual, and publications and hidings stay
pending in the outbox.

The Compose service is named `rabbitmq`. Locally, ports 5672 and 15672 are published on
`127.0.0.1`. On the server only 15672 is published, on `127.0.0.1`.

## Resend command

The API image accepts the argument `resend-recipes`
(`dotnet Happymeal.API.dll resend-recipes`, or
`docker compose ... run --rm --no-deps api resend-recipes`). For every published recipe it
queues one message: `recipe.published` when it is visible, `recipe.hidden` when it was
hidden. Drafts are skipped. It exits with code 0 without starting the web server; the
running API publishes the messages.
