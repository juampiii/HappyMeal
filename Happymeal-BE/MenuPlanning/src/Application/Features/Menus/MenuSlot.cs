using System.Globalization;
using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Features.Menus;

/// <summary>A meal of a week as the route names it, once it is known to be valid for the domain.</summary>
internal sealed record MenuSlot(DateOnly WeekStart, DayOfWeek Day, MealType MealType)
{
    /// <summary>
    /// Reads the parts of the route. An unknown day or meal is a 404; a week start that is not a Monday date is a
    /// validation error, joined with <paramref name="otherFailures"/> so the caller reports every broken field at once.
    /// </summary>
    public static Result<MenuSlot> Parse(
        string weekStart,
        string day,
        string mealType,
        IEnumerable<ValidationFailure> otherFailures)
    {
        var parsedDay = ParseDay(day);
        var parsedMealType = ParseMealType(mealType);
        if (parsedDay is null || parsedMealType is null)
        {
            return MenuErrors.UnknownDayOrMeal();
        }

        List<ValidationFailure> failures = [];
        var parsedWeekStart = ParseWeekStart(weekStart, failures);
        failures.AddRange(otherFailures);
        if (failures.ToValidationError() is { } error)
        {
            return error;
        }

        return Result.Success(new MenuSlot(parsedWeekStart!.Value, parsedDay.Value, parsedMealType.Value));
    }

    /// <summary>The Monday given as <c>yyyy-MM-dd</c>; null, and a failure on <paramref name="failures"/>, otherwise.</summary>
    public static DateOnly? ParseWeekStart(string weekStart, List<ValidationFailure> failures)
    {
        if (DateOnly.TryParseExact(weekStart, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.DayOfWeek == DayOfWeek.Monday)
        {
            return date;
        }

        failures.Add(new ValidationFailure(
            "WeekStart",
            "The week start must be a Monday, as yyyy-MM-dd.",
            ValidationErrorCodes.Invalid));

        return null;
    }

    private static DayOfWeek? ParseDay(string day)
    {
        return day switch
        {
            "monday" => DayOfWeek.Monday,
            "tuesday" => DayOfWeek.Tuesday,
            "wednesday" => DayOfWeek.Wednesday,
            "thursday" => DayOfWeek.Thursday,
            "friday" => DayOfWeek.Friday,
            _ => null
        };
    }

    private static MealType? ParseMealType(string mealType)
    {
        return mealType switch
        {
            "lunch" => MealType.Lunch,
            "dinner" => MealType.Dinner,
            _ => null
        };
    }
}
