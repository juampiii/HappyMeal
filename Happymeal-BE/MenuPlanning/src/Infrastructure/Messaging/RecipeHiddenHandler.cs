using Happymeal.Contracts;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.Messaging.Consuming;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Messaging;

/// <summary>
/// Applies <c>recipe.hidden</c> to the copy of the recipe, and remembers a recipe that it never saw. The consumer
/// saves the context and records the message in the inbox in the same transaction.
/// </summary>
internal sealed class RecipeHiddenHandler(MenuPlanningDbContext dbContext)
    : IMessageHandler<RecipeHiddenIntegrationEvent>
{
    public async Task HandleAsync(
        IncomingMessage<RecipeHiddenIntegrationEvent> message,
        CancellationToken cancellationToken)
    {
        var body = message.Body;
        var recipe = await dbContext.Recipes
            .AsTracking()
            .SingleOrDefaultAsync(recipe => recipe.Id == body.RecipeId, cancellationToken);

        if (recipe is null)
        {
            dbContext.Recipes.Add(Recipe.CreateHidden(body.RecipeId, body.HouseholdId, body.Version));
            return;
        }

        recipe.ApplyHidden(body.Version);
    }
}
