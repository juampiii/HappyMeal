using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Correlation;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging.Outbox;

/// <summary>The outbox of <typeparamref name="TDbContext"/>, for the context of the current scope.</summary>
public interface IOutbox<TDbContext>
    where TDbContext : DbContext
{
    /// <summary>
    /// Adds an integration event to the outbox without saving: it is stored, as it is now, by the next save of
    /// the context, together with the change that caused it. It takes the correlation id of the scope
    /// (<see cref="ICorrelationContext"/>). Returns the id of the message.
    /// </summary>
    Guid Add<TEvent>(
        TEvent integrationEvent,
        DateTimeOffset occurredOn)
        where TEvent : IIntegrationEvent;
}
