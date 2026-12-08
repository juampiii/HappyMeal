---
name: integration-tests-async-side-effects
description: Consult to test what a domain event handler saves, or when a test must wait for the outbox to publish or set aside a message.
---

## Domain events need no waiting

`UnitOfWork` runs the domain event handlers before it saves. When the HTTP response comes back, what they added is already stored, or nothing is:

```csharp
var messages = await QueryAsync(db => db.OutboxMessages.AsNoTracking().ToListAsync());
messages.Should().ContainSingle(m => m.Type == RecipePublishedIntegrationEvent.MessageType);
```

The body is the JSON in `Payload`. To test a handler that fails, throws or raises more events, register it after the ones of the API with `ServiceHarness.CreateServices(Factory, ...)` and save through its `IUnitOfWork` (see `Recipes/DomainEventTransactionTests`).

## Publishing happens later

`OutboxDispatcher` publishes the rows on its own timer, so poll until a condition holds or a timeout expires. Never use a fixed `Task.Delay`.

```csharp
private async Task<T> WaitForAsync<T>(Func<Task<T>> probe, Func<T, bool> isDone, TimeSpan? timeout = null)
{
    var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
    while (true)
    {
        var value = await probe();
        if (isDone(value) || DateTime.UtcNow >= deadline)
        {
            return value;
        }

        await Task.Delay(TimeSpan.FromMilliseconds(250));
    }
}

var waiting = await WaitForAsync(
    () => QueryAsync(db => db.OutboxMessages.AsNoTracking().SingleAsync()),
    m => m.Error is not null);

waiting.Attempts.Should().Be(0);
```

Move `WaitForAsync` to `TestBase` the first time a second test class needs it.

## Failures

- A temporary failure (broker down or not configured) keeps the message pending with its `Error`, uses no attempt and has no limit. It is retried after `Outbox:ClaimTimeout`.
- A message that can never be sent (body over the size limit) gets `DeadLetteredOn` on the first try.

Messages never claimed go first, so do not assert that messages are delivered in the order they were stored.

## Correlation ids

Each request and each scope created by a test has an id of its own, so compare ids between outbox rows or messages instead of choosing one. To queue an event in a test, resolve `IOutbox<TDbContext>` from a scope and save the context of that scope. To check that a log line carries the id, add `Infrastructure/CapturedLogs` as a log provider (see `Recipes/RecipeCorrelationTests` and `Messaging/ConsumerCorrelationTests`).

## Recipe messages

Only publishing a recipe, or hiding a published one, queues a message. The shared factory has no broker, so recipe messages stay pending with the error `Messaging is not configured.` and `ProcessedOn` is never set for them. A test that needs delivery uses `Messaging/RecipePublishingFixture`, which has an API with its own PostgreSQL and RabbitMQ. The outbox of the library alone is tested in `Messaging/OutboxTests`.
