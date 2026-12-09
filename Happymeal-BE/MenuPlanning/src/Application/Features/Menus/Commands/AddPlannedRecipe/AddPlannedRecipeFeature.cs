using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus.Commands.AddPlannedRecipe;

public static class AddPlannedRecipeFeature
{
    /// <param name="RecipeId">Null when the request did not state it.</param>
    /// <param name="Servings">Null means the size of the household.</param>
    public sealed record Command(
        string WeekStart,
        string Day,
        string MealType,
        Guid? RecipeId,
        int? Servings);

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
            var servings = command.Servings ?? household.Size;
            List<ValidationFailure> failures = [];
            failures.AddRange(new[] { MenuValidation.RecipeId(command.RecipeId), MenuValidation.Servings(servings) }
                .OfType<ValidationFailure>());

            var slotResult = MenuSlot.Parse(command.WeekStart, command.Day, command.MealType, failures);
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

            PlannedRecipe? added = null;
            var outcome = await WeekWrite.RunAsync(async () =>
            {
                var menu = await menus.GetForUpdateAsync(household.Id, slot.WeekStart, cancellationToken);
                if (menu is null)
                {
                    menu = WeeklyMenu.Create(Guid.CreateVersion7(), household.Id, slot.WeekStart);
                    menus.Add(menu);
                }

                var result = menu.AddRecipe(slot.Day, slot.MealType, recipe.Id, servings);
                if (result.IsFailure)
                {
                    return Result.Failure(result.Error!);
                }

                added = result.Value;

                return await unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved
                    ? Result.Success()
                    : null;
            });

            return outcome.IsFailure
                ? outcome.Error!
                : Result.Success(PlannedRecipeResponse.From(added!, recipe, household.Size));
        }
    }
}
