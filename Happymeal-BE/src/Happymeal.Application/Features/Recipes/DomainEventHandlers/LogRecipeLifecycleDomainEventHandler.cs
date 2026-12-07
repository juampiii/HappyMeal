using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain.Events;
using Microsoft.Extensions.Logging;

namespace Happymeal.Application.Features.Recipes.DomainEventHandlers;

/// <summary>Reference domain event handler. It runs before the save, so a logged change can still be rejected by it.</summary>
public sealed class LogRecipeLifecycleDomainEventHandler(ILogger<LogRecipeLifecycleDomainEventHandler> logger) :
    IDomainEventHandler<RecipeCreatedDomainEvent>,
    IDomainEventHandler<RecipeUpdatedDomainEvent>,
    IDomainEventHandler<RecipePublishedDomainEvent>,
    IDomainEventHandler<RecipeHiddenDomainEvent>
{
    public Task<Result> HandleAsync(
        RecipeCreatedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} created with name {Name} (correlation {CorrelationId}).",
            domainEvent.RecipeId, domainEvent.Name, correlationId);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> HandleAsync(
        RecipeUpdatedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} updated with name {Name} (correlation {CorrelationId}).",
            domainEvent.RecipeId, domainEvent.Name, correlationId);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> HandleAsync(RecipePublishedDomainEvent domainEvent, Guid correlationId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} version {Version} published (correlation {CorrelationId}).", domainEvent.RecipeId, domainEvent.Version, correlationId);
        return Task.FromResult(Result.Success());
    }
    public Task<Result> HandleAsync(RecipeHiddenDomainEvent domainEvent, Guid correlationId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} hidden (correlation {CorrelationId}).", domainEvent.RecipeId, correlationId);
        return Task.FromResult(Result.Success());
    }
}
