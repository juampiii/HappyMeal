namespace Happymeal.Messaging.Configuration;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>Without a host, messaging is not configured: publishes fail as temporary and nothing is consumed.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 5672;

    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>
    /// The longest accepted <see cref="RetryBaseDelay"/>. The five waits add up to 31 times the base, so
    /// with this one they take about 10 minutes, well under the 30 minutes after which RabbitMQ gives up
    /// on a consumer that has not acknowledged a message.
    /// </summary>
    internal static readonly TimeSpan MaxRetryBaseDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Wait before the first retry of a message whose handling failed. Each following wait is twice the
    /// previous one. A host with a consumer does not start when it is negative or longer than 20 seconds.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);
}
