namespace Happymeal.Messaging;

public sealed class MessagingOptions
{
    public const string SectionName = "Messaging";

    /// <summary>Without a host, messaging is not configured and every publish fails as temporary.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 5672;

    public string? Username { get; set; }

    public string? Password { get; set; }
}
