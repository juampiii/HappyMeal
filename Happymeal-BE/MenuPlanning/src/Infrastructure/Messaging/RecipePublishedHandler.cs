using Happymeal.Contracts;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.Messaging.Consuming;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Messaging;

/// <summary>
/// Applies <c>recipe.published</c> to the copy of the recipe. The consumer saves the context and records the message
/// in the inbox in the same transaction, so a repeated delivery has no second effect.
/// </summary>
internal sealed class RecipePublishedHandler(MenuPlanningDbContext dbContext)
    : IMessageHandler<RecipePublishedIntegrationEvent>
{
    public async Task HandleAsync(
        IncomingMessage<RecipePublishedIntegrationEvent> message,
        CancellationToken cancellationToken)
    {
        var body = message.Body;
        var recipe = await dbContext.Recipes
            .AsTracking()
            .SingleOrDefaultAsync(recipe => recipe.Id == body.RecipeId, cancellationToken);

        if (recipe is null)
        {
            dbContext.Recipes.Add(
                Recipe.CreatePublished(body.RecipeId, body.HouseholdId, body.Version, body.Name, body.Servings));
            return;
        }

        recipe.ApplyPublished(body.Version, body.Name, body.Servings);
    }
}
