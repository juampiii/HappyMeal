using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus.Commands.ReplacePlannedRecipe;

public static class ReplacePlannedRecipeFeature
{
    /// <param name="RecipeId">The new recipe; null when the request did not state it.</param>
    public sealed record Command(
        string WeekStart,
        string Day,
        string MealType,
        Guid PlannedRecipeId,
        Guid? RecipeId);

    public sealed class Handler(
        IWeeklyMenuRepository menus,
        IRecipeRepository recipes,
        IUnitOfWork unitOfWork,
        ICurrentHousehold household,
        MenuCalendar calendar)
    {
        public async Task<Result<PlannedRecipeResponse>> HandleAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            var slotResult = MenuSlot.Parse(
                command.WeekStart,
                command.Day,
                command.MealType,
                new[] { MenuValidation.RecipeId(command.RecipeId) }.OfType<ValidationFailure>());
            if (slotResult.IsFailure)
            {
                return slotResult.Error!;
            }

            var slot = slotResult.Value;
            if (calendar.IsPast(slot.WeekStart))
            {
                return MenuErrors.WeekReadOnly();
            }

            var recipe = await recipes.FindAvailableAsync(household.Id, command.RecipeId!.Value, cancellationToken);
            if (recipe is null)
            {
                return MenuErrors.RecipeNotAvailable();
            }

            PlannedRecipe? replaced = null;
            var outcome = await WeekWrite.RunAsync(async () =>
            {
                var menu = await menus.GetForUpdateAsync(household.Id, slot.WeekStart, cancellationToken);
                if (menu is null)
                {
                    return Result.Failure(MenuErrors.PlannedRecipeNotFound());
                }

                var result = menu.ReplaceRecipe(slot.Day, slot.MealType, command.PlannedRecipeId, recipe.Id);
                if (result.IsFailure)
                {
                    return Result.Failure(result.Error!);
                }

                replaced = result.Value;

                return await unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved
                    ? Result.Success()
                    : null;
            });

            return outcome.IsFailure
                ? outcome.Error!
                : Result.Success(PlannedRecipeResponse.From(replaced!, recipe, household.Size));
        }
    }
}
