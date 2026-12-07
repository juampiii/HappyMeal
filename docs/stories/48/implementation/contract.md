# Contract · 48 · Reliable messaging over RabbitMQ

Approved by the owner at intake (2026-12-07). Changing it needs a new approval.
Fields are only added.

## Message `recipe.changed`

### Topology

| Element | Value |
| --- | --- |
| Exchange | `happymeal.events`, type `topic`, durable |
| Routing key | `recipe.changed` |
| Consumer queue | `<service>.recipe-changed`, durable, one per consumer |
| Failed-message queue | `<queue>.failed`, durable |

### Properties

| AMQP property | Value |
| --- | --- |
| `message_id` | Id of the outbox message (the inbox deduplicates on it) |
| `type` | `recipe.changed` |
| `correlation_id` | Correlation id of the outbox message |
| `content_type` | `application/json` |
| `delivery_mode` | Persistent |
| Header `schema-version` | `1` |

### Body (JSON, camelCase)

| Field | Type | Notes |
| --- | --- | --- |
| `recipeId` | uuid | |
| `householdId` | uuid | |
| `version` | integer | New per-recipe counter. Grows with every change. Not the existing `Recipe.Version`. |
| `status` | string | `draft`, `published` or `hidden` |
| `name` | string | |
| `servings` | integer or null | |
| `tags` | string[] | |
| `ingredients` | object[] | `position` (integer), `name` (string), `quantity` (number or null), `unit` (string or null, unit code), `remark` (string or null) |

No steps and no description. One recipe per message, never truncated.

### Consumer rule

Ignore only a message whose `version` is **strictly lower** than the one applied. Applying
the same version again is harmless, so a resend also repairs damaged data.

## Configuration shared by the API and the deployment

| Configuration key | Environment variable of the API | Value in Compose |
| --- | --- | --- |
| `Messaging:Host` | `Messaging__Host` | `rabbitmq` |
| `Messaging:Port` | `Messaging__Port` | Optional, default `5672` |
| `Messaging:Username` | `Messaging__Username` | `happymeal` |
| `Messaging:Password` | `Messaging__Password` | `${RABBITMQ_PASSWORD}` |

Without `Messaging:Host` the API starts and answers as usual, and recipe changes stay
pending in the outbox.

The Compose service is named `rabbitmq`. Locally, ports 5672 and 15672 are published on
`127.0.0.1`. On the server only 15672 is published, on `127.0.0.1`.

## Resend command

The API image accepts the argument `resend-recipes`
(`dotnet Happymeal.API.dll resend-recipes`, or
`docker compose ... run --rm --no-deps api resend-recipes`). It queues one outbox message
per recipe, hidden ones included, and exits with code 0. It does not start the web server;
the running API publishes the messages.
