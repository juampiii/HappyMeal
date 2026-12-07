using Happymeal.Common.Results;

namespace Happymeal.Common.DomainEvents;

/// <summary>
/// Reacts to a domain event before the change that raised it is saved. What the handler changes is saved with
/// that change, so it must not save, and a failure discards everything.
/// </summary>
public interface IDomainEventHandler<in TDomainEvent> where TDomainEvent : IDomainEvent
{
    Task<Result> HandleAsync(TDomainEvent domainEvent, Guid correlationId, CancellationToken cancellationToken = default);
}
