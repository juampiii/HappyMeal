namespace Happymeal.Infrastructure.Outbox;

/// <summary>The outbox message being delivered, for a handler that needs its identity. One per scope.</summary>
internal sealed class OutboxDelivery
{
    public Guid MessageId { get; set; }
}
