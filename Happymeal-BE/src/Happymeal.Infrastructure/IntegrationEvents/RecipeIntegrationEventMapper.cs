using Happymeal.Contracts;
using Happymeal.Domain;

namespace Happymeal.Infrastructure.IntegrationEvents;

internal static class RecipeIntegrationEventMapper
{
    public static RecipePublishedIntegrationEvent MapToPublished(Recipe recipe)
    {
        return new RecipePublishedIntegrationEvent(
            RecipeId: recipe.Id,
            HouseholdId: recipe.HouseholdId,
            Version: recipe.ChangeCounter,
            Name: recipe.Name,
            Servings: recipe.Servings,
            Tags: [.. recipe.Tags.Select(tag => tag.Name)],
            Ingredients: [.. recipe.Ingredients
                .OrderBy(ingredient => ingredient.Position)
                .Select(ingredient => new RecipePublishedIngredient(
                    Position: ingredient.Position,
                    Name: ingredient.Name,
                    Quantity: ingredient.Quantity,
                    Unit: ingredient.Unit?.Code,
                    Remark: ingredient.Remark))]);
    }

    public static RecipeHiddenIntegrationEvent MapToHidden(Recipe recipe)
    {
        return new RecipeHiddenIntegrationEvent(
            RecipeId: recipe.Id,
            HouseholdId: recipe.HouseholdId,
            Version: recipe.ChangeCounter);
    }
}
