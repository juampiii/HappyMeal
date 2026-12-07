using Happymeal.Common.Results;

namespace Happymeal.Common.DomainEvents;

public interface IDomainEventDispatcher
{
    Task<Result> DispatchAsync<TDomainEvent>(
        TDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
        where TDomainEvent : IDomainEvent;
}
