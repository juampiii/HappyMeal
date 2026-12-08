namespace Happymeal.Messaging.Inbox;

/// <summary>A message that a consumer already processed. RabbitMQ can deliver a message more than once.</summary>
public sealed class InboxMessage
{
    public Guid MessageId { get; init; }

    public required string Queue { get; init; }

    public DateTime ProcessedOnUtc { get; init; }
}
