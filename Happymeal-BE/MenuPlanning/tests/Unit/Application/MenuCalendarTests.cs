using Happymeal.MenuPlanning.Application.Common;

namespace Happymeal.MenuPlanning.UnitTests.Application;

public class MenuCalendarTests
{
    private static readonly TimeZoneInfo Madrid = TimeZoneInfo.FindSystemTimeZoneById(MenuCalendar.DefaultTimeZoneId);

    private static MenuCalendar CalendarAt(string utcInstant, TimeZoneInfo? zone = null)
    {
        var provider = new FixedTimeProvider(DateTimeOffset.Parse(utcInstant, System.Globalization.CultureInfo.InvariantCulture));

        return new MenuCalendar(provider, zone ?? Madrid);
    }

    [Theory]
    [InlineData("2026-12-07", "2026-12-07")]
    [InlineData("2026-12-09", "2026-12-07")]
    [InlineData("2026-12-13", "2026-12-07")]
    [InlineData("2026-12-14", "2026-12-14")]
    [InlineData("2027-01-01", "2026-12-28")]
    public void MondayOf_GivesTheMondayOfTheWeek_SundayBelongingToTheWeekThatEnds(string date, string monday)
    {
        MenuCalendar.MondayOf(DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(DateOnly.Parse(monday, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Today_IsTheDateInTheZone_NotInUtc()
    {
        // 23:30 UTC on Sunday is already 00:30 on Monday in Madrid (UTC+1 in winter).
        var calendar = CalendarAt("2026-12-06T23:30:00Z");

        calendar.Today.Should().Be(new DateOnly(2026, 12, 7));
        calendar.CurrentWeekStart.Should().Be(new DateOnly(2026, 12, 7));
    }

    [Theory]
    // Monday just after midnight in Madrid: the new week is the current one and the one before is past.
    [InlineData("2026-12-06T23:00:30Z", "2026-12-07", false)]
    [InlineData("2026-12-06T23:00:30Z", "2026-11-30", true)]
    // Sunday night, one minute before midnight in Madrid: the week that ends is still the current one.
    [InlineData("2026-12-06T22:59:30Z", "2026-11-30", false)]
    [InlineData("2026-12-06T22:59:30Z", "2026-12-07", false)]
    [InlineData("2026-12-09T10:00:00Z", "2026-11-30", true)]
    [InlineData("2026-12-09T10:00:00Z", "2026-12-14", false)]
    // Daylight saving began on Sunday 2026-03-29 (UTC+2 from then): midnight of Monday is 22:00 UTC on Sunday.
    [InlineData("2026-03-29T21:30:00Z", "2026-03-23", false)]
    [InlineData("2026-03-29T22:30:00Z", "2026-03-23", true)]
    [InlineData("2026-03-29T22:30:00Z", "2026-03-30", false)]
    // Daylight saving ended on Sunday 2026-10-25 (UTC+1 from then): midnight of Monday is 23:00 UTC on Sunday.
    [InlineData("2026-10-25T22:30:00Z", "2026-10-19", false)]
    [InlineData("2026-10-25T23:30:00Z", "2026-10-19", true)]
    public void IsPast_ChangesAtMidnightOfMondayInTheZone(string utcInstant, string weekStart, bool expected)
    {
        var calendar = CalendarAt(utcInstant);

        calendar.IsPast(DateOnly.Parse(weekStart, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);
    }

    [Fact]
    public void IsPast_FollowsTheConfiguredZone()
    {
        var instant = "2026-12-06T23:30:00Z";

        CalendarAt(instant, Madrid).IsPast(new DateOnly(2026, 11, 30)).Should().BeTrue();
        CalendarAt(instant, TimeZoneInfo.Utc).IsPast(new DateOnly(2026, 11, 30)).Should().BeFalse();
    }
}
