using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus.Commands.ChangeServings;

public static class ChangeServingsFeature
{
    public sealed record Command(
        string WeekStart,
        string Day,
        string MealType,
        Guid PlannedRecipeId,
        int Servings);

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
                new[] { MenuValidation.Servings(command.Servings) }.OfType<ValidationFailure>());
            if (slotResult.IsFailure)
            {
                return slotResult.Error!;
            }

            var slot = slotResult.Value;
            if (calendar.IsPast(slot.WeekStart))
            {
                return MenuErrors.WeekReadOnly();
            }

            PlannedRecipe? changed = null;
            var outcome = await WeekWrite.RunAsync(async () =>
            {
                var menu = await menus.GetForUpdateAsync(household.Id, slot.WeekStart, cancellationToken);
                if (menu is null)
                {
                    return Result.Failure(MenuErrors.PlannedRecipeNotFound());
                }

                var result = menu.ChangeServings(slot.Day, slot.MealType, command.PlannedRecipeId, command.Servings);
                if (result.IsFailure)
                {
                    return Result.Failure(result.Error!);
                }

                changed = result.Value;

                return await unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved
                    ? Result.Success()
                    : null;
            });
            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }

            var copies = await recipes.GetByIdsAsync(household.Id, [changed!.RecipeId], cancellationToken);

            return Result.Success(PlannedRecipeResponse.From(changed, copies.FirstOrDefault(), household.Size));
        }
    }
}
