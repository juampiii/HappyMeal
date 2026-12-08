using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Messaging.Publishing;

/// <summary>
/// A message to publish. <paramref name="Body"/> is sent as camelCase JSON, with the type and the schema
/// version that <typeparamref name="TEvent"/> declares.
/// </summary>
public sealed record OutgoingMessage<TEvent>(
    Guid MessageId,
    Guid CorrelationId,
    TEvent Body)
    where TEvent : IIntegrationEvent;
