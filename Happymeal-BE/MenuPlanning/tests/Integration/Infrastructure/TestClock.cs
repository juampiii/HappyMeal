namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>A clock that the test moves.</summary>
internal sealed class TestClock(string utcInstant) : TimeProvider
{
    private DateTimeOffset _now = Parse(utcInstant);

    public void Set(string utcInstant)
    {
        _now = Parse(utcInstant);
    }

    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }

    private static DateTimeOffset Parse(string utcInstant)
    {
        return DateTimeOffset.Parse(utcInstant, global::System.Globalization.CultureInfo.InvariantCulture);
    }
}
