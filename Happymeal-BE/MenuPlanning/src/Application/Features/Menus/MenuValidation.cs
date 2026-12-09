using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus;

/// <summary>The rules of the body of a request. The domain throws or fails for the same input, so they run first.</summary>
internal static class MenuValidation
{
    public static ValidationFailure? Servings(int servings)
    {
        return servings >= WeeklyMenu.MinServings
            ? null
            : new ValidationFailure("Servings", "Servings must be at least 1.", ValidationErrorCodes.Positive);
    }

    public static ValidationFailure? RecipeId(Guid? recipeId)
    {
        if (recipeId is null)
        {
            return new ValidationFailure("RecipeId", "The recipe is required.", ValidationErrorCodes.Required);
        }

        return recipeId == Guid.Empty
            ? new ValidationFailure("RecipeId", "The recipe id cannot be empty.", ValidationErrorCodes.EmptyId)
            : null;
    }
}
