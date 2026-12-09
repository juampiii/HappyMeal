using Happymeal.Common.Results;
using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;

namespace Happymeal.MenuPlanning.Application.Features.Menus.Commands.RemovePlannedRecipe;

public static class RemovePlannedRecipeFeature
{
    public sealed record Command(
        string WeekStart,
        string Day,
        string MealType,
        Guid PlannedRecipeId);

    public sealed class Handler(
        IWeeklyMenuRepository menus,
        IUnitOfWork unitOfWork,
        ICurrentHousehold household,
        MenuCalendar calendar)
    {
        public async Task<Result> HandleAsync(Command command, CancellationToken cancellationToken = default)
        {
            var slotResult = MenuSlot.Parse(command.WeekStart, command.Day, command.MealType, []);
            if (slotResult.IsFailure)
            {
                return slotResult.Error!;
            }

            var slot = slotResult.Value;
            if (calendar.IsPast(slot.WeekStart))
            {
                return MenuErrors.WeekReadOnly();
            }

            return await WeekWrite.RunAsync(async () =>
            {
                var menu = await menus.GetForUpdateAsync(household.Id, slot.WeekStart, cancellationToken);
                if (menu is null)
                {
                    return Result.Failure(MenuErrors.PlannedRecipeNotFound());
                }

                var result = menu.RemoveRecipe(slot.Day, slot.MealType, command.PlannedRecipeId);
                if (result.IsFailure)
                {
                    return result;
                }

                return await unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved
                    ? Result.Success()
                    : null;
            });
        }
    }
}
