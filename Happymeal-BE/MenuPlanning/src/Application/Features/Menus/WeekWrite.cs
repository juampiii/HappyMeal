using Happymeal.Common.Results;

namespace Happymeal.MenuPlanning.Application.Features.Menus;

internal static class WeekWrite
{
    private const int Attempts = 5;

    /// <summary>
    /// Runs a change that loads a week, applies the change and saves. When the save finds that another request wrote
    /// the same week or meal first, the attempt answers null and the change is made again on what is stored now; if
    /// that also collides, the recipe is taken to be a duplicate, which is what a concurrent add of it means.
    /// </summary>
    public static async Task<Result> RunAsync(Func<Task<Result?>> attempt)
    {
        for (var number = 1; number <= Attempts; number++)
        {
            var result = await attempt();
            if (result is not null)
            {
                return result;
            }
        }

        return MenuErrors.RecipeAlreadyInMeal();
    }
}
