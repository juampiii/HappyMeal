using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain;
using Happymeal.Domain.Events;
using Happymeal.Infrastructure.Database;
using Happymeal.Messaging.Outbox;

namespace Happymeal.Infrastructure.IntegrationEvents;

/// <summary>
/// Adds the publication of a recipe, and the hiding of a published one, to the outbox. It takes the message from
/// the aggregate that is about to be saved, so the message and the change are committed together. Drafts are
/// never sent.
/// </summary>
internal sealed class QueueRecipeIntegrationEventDomainEventHandler(
    HappymealDbContext dbContext,
    IOutbox<HappymealDbContext> outbox,
    TimeProvider timeProvider) :
    IDomainEventHandler<RecipePublishedDomainEvent>,
    IDomainEventHandler<RecipeHiddenDomainEvent>
{
    public Task<Result> HandleAsync(
        RecipePublishedDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        var recipe = FindRecipe(domainEvent.RecipeId);
        outbox.Add(RecipeIntegrationEventMapper.MapToPublished(recipe), timeProvider.GetUtcNow());

        return Task.FromResult(Result.Success());
    }

    public Task<Result> HandleAsync(
        RecipeHiddenDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        var recipe = FindRecipe(domainEvent.RecipeId);
        if (recipe.IsPublished)
        {
            outbox.Add(RecipeIntegrationEventMapper.MapToHidden(recipe), timeProvider.GetUtcNow());
        }

        return Task.FromResult(Result.Success());
    }

    private Recipe FindRecipe(Guid recipeId)
    {
        // The recipe raised the event, so the context tracks it.
        return dbContext.Recipes.Local.FindEntry(recipeId)?.Entity
            ?? throw new InvalidOperationException($"Recipe {recipeId} is not tracked by the context.");
    }
}
