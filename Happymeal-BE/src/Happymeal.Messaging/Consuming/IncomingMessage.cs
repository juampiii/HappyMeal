using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Messaging.Consuming;

/// <summary>A received message. <paramref name="Body"/> is read from camelCase JSON.</summary>
public sealed record IncomingMessage<TEvent>(
    Guid MessageId,
    string Type,
    int SchemaVersion,
    Guid CorrelationId,
    TEvent Body)
    where TEvent : IIntegrationEvent;
