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
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} created with name {Name}.",
            domainEvent.RecipeId, domainEvent.Name);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> HandleAsync(
        RecipeUpdatedDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} updated with name {Name}.",
            domainEvent.RecipeId, domainEvent.Name);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> HandleAsync(RecipePublishedDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} version {Version} published.", domainEvent.RecipeId, domainEvent.Version);
        return Task.FromResult(Result.Success());
    }
    public Task<Result> HandleAsync(RecipeHiddenDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Recipe {RecipeId} hidden.", domainEvent.RecipeId);
        return Task.FromResult(Result.Success());
    }
}
