using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Messaging.Publishing;

/// <summary>
/// A message to publish. <paramref name="Body"/> is sent as camelCase JSON, with the type and the schema
/// version that <typeparamref name="TEvent"/> declares. <paramref name="TraceParent"/> is an optional W3C
/// <c>traceparent</c> that is sent as the header of that name, so the consumer joins that trace.
/// </summary>
public sealed record OutgoingMessage<TEvent>(
    Guid MessageId,
    Guid CorrelationId,
    TEvent Body,
    string? TraceParent = null)
    where TEvent : IIntegrationEvent;
