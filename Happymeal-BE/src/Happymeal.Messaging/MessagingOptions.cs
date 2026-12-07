namespace Happymeal.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>Without a host, messaging is not configured: publishes fail as temporary and nothing is consumed.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 5672;

    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>
    /// Wait before the first retry of a message whose handling failed. Each following wait is twice the
    /// previous one.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);
}
