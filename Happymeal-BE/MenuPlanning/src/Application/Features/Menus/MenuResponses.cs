using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus;

public sealed record PlannedRecipeResponse(
    Guid Id,
    Guid RecipeId,
    string Name,
    int Servings,
    bool ExceedsHouseholdSize,
    bool RecipeHidden)
{
    /// <param name="copy">The copy of the recipe, from which the last known name and the hidden mark come.</param>
    internal static PlannedRecipeResponse From(PlannedRecipe planned, Recipe? copy, int householdSize)
    {
        return new PlannedRecipeResponse(
            planned.Id,
            planned.RecipeId,
            copy?.Name ?? string.Empty,
            planned.Servings,
            planned.Servings > householdSize,
            copy?.IsHidden ?? false);
    }
}

public sealed record MealResponse(string MealType, IReadOnlyList<PlannedRecipeResponse> PlannedRecipes);

public sealed record DayResponse(string Day, DateOnly Date, IReadOnlyList<MealResponse> Meals);

public sealed record WeekResponse(
    DateOnly WeekStart,
    bool IsPast,
    int HouseholdSize,
    IReadOnlyList<DayResponse> Days);
