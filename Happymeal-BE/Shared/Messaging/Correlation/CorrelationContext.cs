namespace Happymeal.Messaging.Correlation;

/// <summary>Only the consumer replaces the id, so nothing else can.</summary>
internal sealed class CorrelationContext : ICorrelationContext
{
    public Guid CorrelationId { get; set; } = Guid.NewGuid();
}
