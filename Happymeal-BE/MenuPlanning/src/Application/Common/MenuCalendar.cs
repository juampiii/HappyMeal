namespace Happymeal.MenuPlanning.Application.Common;

/// <summary>
/// Which day it is for the household and which weeks are past. "Today" is the date in the configured time zone, so
/// the week changes at midnight there and not in UTC. A week is past when its Monday is earlier than the Monday of
/// the current week.
/// </summary>
public sealed class MenuCalendar
{
    public const string DefaultTimeZoneId = "Europe/Madrid";

    private readonly TimeProvider _timeProvider;
    private readonly TimeZoneInfo _timeZone;

    public MenuCalendar(TimeProvider timeProvider, TimeZoneInfo timeZone)
    {
        _timeProvider = timeProvider;
        _timeZone = timeZone;
    }

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_timeProvider.GetUtcNow(), _timeZone).DateTime);

    public DateOnly CurrentWeekStart => MondayOf(Today);

    public bool IsPast(DateOnly weekStart)
    {
        return weekStart < CurrentWeekStart;
    }

    public static DateOnly MondayOf(DateOnly date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;

        return date.AddDays(-daysSinceMonday);
    }
}
