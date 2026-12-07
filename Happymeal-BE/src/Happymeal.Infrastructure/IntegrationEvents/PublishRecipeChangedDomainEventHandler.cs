using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Contracts;
using Happymeal.Domain;
using Happymeal.Domain.Events;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Outbox;
using Happymeal.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Infrastructure.IntegrationEvents;

/// <summary>
/// Publishes the current state of the recipe, not the one at the time of the event. Two changes in a row can
/// publish the same state twice, which consumers tolerate thanks to the version.
/// </summary>
internal sealed class PublishRecipeChangedDomainEventHandler(
    HappymealDbContext dbContext,
    IMessagePublisher publisher,
    OutboxDelivery delivery) :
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
        return PublishAsync(domainEvent.RecipeId, correlationId, cancellationToken);
    }

    public Task<Result> HandleAsync(
        RecipeUpdatedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return PublishAsync(domainEvent.RecipeId, correlationId, cancellationToken);
    }

    public Task<Result> HandleAsync(
        RecipePublishedDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return PublishAsync(domainEvent.RecipeId, correlationId, cancellationToken);
    }

    public Task<Result> HandleAsync(
        RecipeHiddenDomainEvent domainEvent,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        return PublishAsync(domainEvent.RecipeId, correlationId, cancellationToken);
    }

    private async Task<Result> PublishAsync(
        Guid recipeId,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        // By id alone: there is no user request, so there is no current household to filter by.
        var recipe = await dbContext.Recipes
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == recipeId, cancellationToken);
        if (recipe is null)
        {
            return Error.Failure($"Recipe {recipeId} was not found.", OutboxErrorCodes.Undeliverable);
        }

        var message = new OutgoingMessage(
            MessageId: delivery.MessageId,
            Type: RecipeChanged.MessageType,
            SchemaVersion: RecipeChanged.SchemaVersion,
            CorrelationId: correlationId,
            Body: MapToMessage(recipe));
        var published = await publisher.PublishAsync(message, cancellationToken);

        return published.Status switch
        {
            PublishStatus.Published => Result.Success(),
            PublishStatus.TemporaryFailure => Error.Unavailable(published.Error!, ErrorCodes.Failure),
            _ => Error.Failure(published.Error!, OutboxErrorCodes.Undeliverable)
        };
    }

    private static RecipeChanged MapToMessage(Recipe recipe)
    {
        return new RecipeChanged(
            RecipeId: recipe.Id,
            HouseholdId: recipe.HouseholdId,
            Version: recipe.ChangeCounter,
            Status: MapToStatus(recipe),
            Name: recipe.Name,
            Servings: recipe.Servings,
            Tags: [.. recipe.Tags.Select(tag => tag.Name)],
            Ingredients: [.. recipe.Ingredients
                .OrderBy(ingredient => ingredient.Position)
                .Select(ingredient => new RecipeChangedIngredient(
                    Position: ingredient.Position,
                    Name: ingredient.Name,
                    Quantity: ingredient.Quantity,
                    Unit: ingredient.Unit?.Code,
                    Remark: ingredient.Remark))]);
    }

    private static string MapToStatus(Recipe recipe)
    {
        if (recipe.IsHidden)
        {
            return RecipeChangedStatus.Hidden;
        }

        return recipe.IsPublished ? RecipeChangedStatus.Published : RecipeChangedStatus.Draft;
    }
}
