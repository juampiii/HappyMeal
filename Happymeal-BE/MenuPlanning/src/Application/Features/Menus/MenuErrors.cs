using Happymeal.Common.Results;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus;

internal static class MenuErrors
{
    public static Error WeekReadOnly()
    {
        return Error.Conflict("A past week cannot be changed.", MenuErrorCodes.WeekReadOnly);
    }

    public static Error RecipeNotAvailable()
    {
        return Error.NotFound("The recipe is not available.", MenuErrorCodes.RecipeNotAvailable);
    }

    public static Error RecipeAlreadyInMeal()
    {
        return Error.Conflict("The recipe is already in that meal.", MenuErrorCodes.RecipeAlreadyInMeal);
    }

    public static Error PlannedRecipeNotFound()
    {
        return Error.NotFound("The planned recipe was not found.", MenuErrorCodes.PlannedRecipeNotFound);
    }

    public static Error UnknownDayOrMeal()
    {
        return Error.NotFound("There is no such day or meal.");
    }
}
