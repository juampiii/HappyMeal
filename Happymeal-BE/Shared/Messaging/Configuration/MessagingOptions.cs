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
    /// with this one they take about 10 minutes. With six attempts of <see cref="MaxHandlerTimeout"/> they stay
    /// under 30 minutes, the acknowledgement timeout of RabbitMQ. Since RabbitMQ 4.3 that timeout only applies
    /// to quorum queues, and these queues are classic; the limit stays.
    /// </summary>
    internal static readonly TimeSpan MaxRetryBaseDelay = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Wait before the first retry of a message whose handling failed. Each following wait is twice the
    /// previous one. A host with a consumer does not start when it is negative or longer than 20 seconds.
    /// </summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>The longest accepted <see cref="HandlerTimeout"/>.</summary>
    internal static readonly TimeSpan MaxHandlerTimeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Time limit of each attempt to handle a message. When it passes, the token of the handler is cancelled,
    /// nothing of the attempt is committed and it counts as failed. A handler that ignores the token is not
    /// interrupted. A host with a consumer does not start when it is not positive or longer than 3 minutes.
    /// </summary>
    public TimeSpan HandlerTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
