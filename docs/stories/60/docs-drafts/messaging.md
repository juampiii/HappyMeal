# Messaging

Services exchange information through RabbitMQ. Use this page to know what runs, what happens when a message fails and where to find the operating steps.

## What runs

Since 2026-12-08, RabbitMQ runs on the server next to the recipe book, which sends `recipe.published` and `recipe.hidden`. MenuPlanning consumes both, from the queues `menuplanning.recipe-published` and `menuplanning.recipe-hidden`.

- The management panel is reachable only through an SSH tunnel.
- The recipe book works without RabbitMQ; messages wait in its outbox.
- RabbitMQ is not backed up.

## When a message fails

This behaviour was deployed to `testing` on 2026-12-23.

| Situation | What happens to the message |
| --- | --- |
| It cannot be read | It goes to `<queue>.failed` at once, without retries. |
| An attempt fails and the consumer database cannot be reached | It waits in its queue, with no time limit and without using retries, and is processed when the database is back. Later messages build up in *Ready*. |
| An attempt fails for any other reason | It is retried 5 times and then goes to `<queue>.failed`. |

- Messages in `.failed` stay there until somebody moves them.
- A wrong database password also counts as unreachable, so the consumer keeps waiting.
- Nothing alerts about messages in `.failed` or about a waiting consumer: check the panel and the consumer logs.

Not verified on the server: that both `menuplanning` queues have a consumer, and the behaviour during a database outage (covered by integration tests only).

## Links

- [Operating guide](https://github.com/juampiii/HappyMeal/blob/develop/Happymeal-BE/deploy/messaging.md) (in Spanish)
- [ADR 0003: reliable messaging](/Technical-decisions/0003-reliable-messaging)
- [Story document: reliable messaging](https://github.com/juampiii/HappyMeal/blob/develop/docs/stories/48/README.md)
- [Story document: failure handling in the consumer](https://github.com/juampiii/HappyMeal/blob/develop/docs/stories/60/README.md)
