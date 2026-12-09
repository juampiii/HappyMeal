using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus.Queries.GetWeek;

public static class GetWeekFeature
{
    private static readonly DayOfWeek[] PlannedDays =
    [
        DayOfWeek.Monday,
        DayOfWeek.Tuesday,
        DayOfWeek.Wednesday,
        DayOfWeek.Thursday,
        DayOfWeek.Friday
    ];

    private static readonly MealType[] MealTypes = [MealType.Lunch, MealType.Dinner];

    /// <param name="WeekStart">The Monday of the week as <c>yyyy-MM-dd</c>, as the route gives it.</param>
    public sealed record Query(string WeekStart);

    public sealed class Handler(
        IWeeklyMenuRepository menus,
        IRecipeRepository recipes,
        ICurrentHousehold household,
        MenuCalendar calendar)
    {
        public async Task<Result<WeekResponse>> HandleAsync(Query query, CancellationToken cancellationToken = default)
        {
            List<ValidationFailure> failures = [];
            var weekStart = MenuSlot.ParseWeekStart(query.WeekStart, failures);
            if (failures.ToValidationError() is { } error)
            {
                return error;
            }

            // Reading never creates the week: one that nobody planned is answered empty.
            var menu = await menus.GetAsync(household.Id, weekStart!.Value, cancellationToken);
            var recipeIds = menu is null
                ? []
                : (IReadOnlyCollection<Guid>)[.. menu.Meals.SelectMany(meal => meal.PlannedRecipes).Select(planned => planned.RecipeId).Distinct()];
            var copies = recipeIds.Count == 0
                ? []
                : await recipes.GetByIdsAsync(household.Id, recipeIds, cancellationToken);
            var copiesById = copies.ToDictionary(copy => copy.Id);

            return Result.Success(Build(weekStart.Value, menu, copiesById));
        }

        private WeekResponse Build(DateOnly weekStart, WeeklyMenu? menu, Dictionary<Guid, Recipe> copies)
        {
            var days = new List<DayResponse>();
            foreach (var day in PlannedDays)
            {
                var date = weekStart.AddDays((int)day - (int)DayOfWeek.Monday);
                var meals = new List<MealResponse>();
                foreach (var mealType in MealTypes)
                {
                    var stored = menu?.Meals.FirstOrDefault(meal => meal.Day == day && meal.MealType == mealType);
                    IReadOnlyList<PlannedRecipeResponse> planned = stored is null
                        ? []
                        : [.. stored.PlannedRecipes
                            .OrderBy(item => item.Position)
                            .Select(item => PlannedRecipeResponse.From(item, copies.GetValueOrDefault(item.RecipeId), household.Size))];
                    meals.Add(new MealResponse(mealType.ToString().ToLowerInvariant(), planned));
                }

                days.Add(new DayResponse(day.ToString().ToLowerInvariant(), date, meals));
            }

            return new WeekResponse(weekStart, calendar.IsPast(weekStart), household.Size, days);
        }
    }
}
