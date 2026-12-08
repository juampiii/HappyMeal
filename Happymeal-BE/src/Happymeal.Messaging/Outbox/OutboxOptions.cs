namespace Happymeal.Messaging.Outbox;

/// <summary>How the outbox is dispatched. A host with a dispatcher does not start with a value out of range.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>From 1 second to 1 hour.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>From 1 to 500.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>From 1 to 100. A broker that is down or not configured uses no attempt.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>From 10 seconds to 1 hour.</summary>
    public TimeSpan ClaimTimeout { get; set; } = TimeSpan.FromMinutes(1);
}
