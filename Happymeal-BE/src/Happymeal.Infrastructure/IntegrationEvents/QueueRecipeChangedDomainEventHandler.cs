using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain.Events;
using Happymeal.Infrastructure.Database;
using Happymeal.Messaging;

namespace Happymeal.Infrastructure.IntegrationEvents;

/// <summary>
/// Adds the state of a changed recipe to the outbox. It takes it from the aggregate that is about to be saved,
/// so the message and the change are committed together.
/// </summary>
internal sealed class QueueRecipeChangedDomainEventHandler(
    HappymealDbContext dbContext,
    TimeProvider timeProvider) :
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
        return QueueAsync(domainEvent.RecipeId, correlationId);
    }

    public Task<Result> HandleAsync(
        RecipeUpdatedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return QueueAsync(domainEvent.RecipeId, correlationId);
    }

    public Task<Result> HandleAsync(
        RecipePublishedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return QueueAsync(domainEvent.RecipeId, correlationId);
    }

    public Task<Result> HandleAsync(
        RecipeHiddenDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return QueueAsync(domainEvent.RecipeId, correlationId);
    }

    private Task<Result> QueueAsync(
        Guid recipeId,
        Guid correlationId)
    {
        // The recipe raised the event, so the context tracks it.
        var recipe = dbContext.Recipes.Local.FindEntry(recipeId)?.Entity
            ?? throw new InvalidOperationException($"Recipe {recipeId} is not tracked by the context.");

        dbContext.AddToOutbox(
            RecipeChangedMapper.MapToIntegrationEvent(recipe),
            correlationId,
            timeProvider.GetUtcNow());

        return Task.FromResult(Result.Success());
    }
}
