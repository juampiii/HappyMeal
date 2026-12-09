using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.MenuPlanning.Domain;

/// <summary>
/// What a household plans for the meals of one week, Monday to Friday. A week is created by the first change, so an
/// unplanned week has no row. The rule that a past week is read-only and the time zone belong to the handlers.
/// </summary>
public sealed class WeeklyMenu
{
    public const int MinServings = 1;

    private readonly List<Meal> _meals = [];

    private WeeklyMenu()
    {
    }

    public Guid Id { get; private set; }

    public Guid HouseholdId { get; private set; }

    /// <summary>The Monday of the week.</summary>
    public DateOnly WeekStart { get; private set; }

    public IReadOnlyCollection<Meal> Meals => _meals;

    /// <param name="weekStart">Must be a Monday: the caller validates the date it receives.</param>
    public static WeeklyMenu Create(Guid id, Guid householdId, DateOnly weekStart)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(householdId, Guid.Empty);
        if (weekStart.DayOfWeek != DayOfWeek.Monday)
        {
            throw new ArgumentOutOfRangeException(nameof(weekStart), weekStart, "The week starts on a Monday.");
        }

        return new WeeklyMenu { Id = id, HouseholdId = householdId, WeekStart = weekStart };
    }

    /// <summary>Adds a recipe at the end of a meal. The meal is created if it was empty.</summary>
    public Result<PlannedRecipe> AddRecipe(DayOfWeek day, MealType mealType, Guid recipeId, int servings)
    {
        if (ValidateServings(servings) is { } error)
        {
            return error;
        }

        var meal = FindMeal(day, mealType);
        if (meal is not null && meal.Contains(recipeId))
        {
            return AlreadyInMeal();
        }

        if (meal is null)
        {
            ValidateDay(day);
            meal = new Meal(Guid.CreateVersion7(), day, mealType);
            _meals.Add(meal);
        }

        return Result.Success(meal.Add(recipeId, servings));
    }

    public Result<PlannedRecipe> ChangeServings(DayOfWeek day, MealType mealType, Guid plannedRecipeId, int servings)
    {
        if (ValidateServings(servings) is { } error)
        {
            return error;
        }

        var planned = FindMeal(day, mealType)?.Find(plannedRecipeId);
        if (planned is null)
        {
            return NotFound();
        }

        planned.Servings = servings;

        return Result.Success(planned);
    }

    /// <summary>Replaces the dish and keeps the servings and the position. Refused when the recipe is already in the meal.</summary>
    public Result<PlannedRecipe> ReplaceRecipe(DayOfWeek day, MealType mealType, Guid plannedRecipeId, Guid recipeId)
    {
        var meal = FindMeal(day, mealType);
        var planned = meal?.Find(plannedRecipeId);
        if (meal is null || planned is null)
        {
            return NotFound();
        }

        if (meal.Contains(recipeId))
        {
            return AlreadyInMeal();
        }

        planned.ReplaceRecipe(recipeId);

        return Result.Success(planned);
    }

    public Result RemoveRecipe(DayOfWeek day, MealType mealType, Guid plannedRecipeId)
    {
        var meal = FindMeal(day, mealType);
        var planned = meal?.Find(plannedRecipeId);
        if (meal is null || planned is null)
        {
            return NotFound();
        }

        meal.Remove(planned);

        return Result.Success();
    }

    private Meal? FindMeal(DayOfWeek day, MealType mealType)
    {
        return _meals.FirstOrDefault(meal => meal.Day == day && meal.MealType == mealType);
    }

    private static void ValidateDay(DayOfWeek day)
    {
        if (day is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            throw new ArgumentOutOfRangeException(nameof(day), day, "Meals are planned from Monday to Friday.");
        }
    }

    private static Error? ValidateServings(int servings)
    {
        if (servings >= MinServings)
        {
            return null;
        }

        ValidationFailure[] failures =
        [
            new("Servings", "Servings must be at least 1.", ValidationErrorCodes.Positive)
        ];

        return failures.ToValidationError();
    }

    private static Error AlreadyInMeal()
    {
        return Error.Conflict("The recipe is already in that meal.", MenuErrorCodes.RecipeAlreadyInMeal);
    }

    private static Error NotFound()
    {
        return Error.NotFound("The planned recipe was not found.", MenuErrorCodes.PlannedRecipeNotFound);
    }
}
