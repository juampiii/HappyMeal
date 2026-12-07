using Happymeal.Contracts;
using Happymeal.Domain;

namespace Happymeal.Infrastructure.IntegrationEvents;

internal static class RecipeChangedMapper
{
    public static RecipeChangedIntegrationEvent MapToIntegrationEvent(Recipe recipe)
    {
        return new RecipeChangedIntegrationEvent(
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
