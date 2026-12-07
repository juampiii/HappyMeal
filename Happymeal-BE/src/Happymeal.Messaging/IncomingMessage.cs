namespace Happymeal.Messaging;

/// <summary>A received message. <paramref name="Body"/> is read from camelCase JSON.</summary>
public sealed record IncomingMessage<TBody>(
    Guid MessageId,
    string Type,
    int SchemaVersion,
    Guid CorrelationId,
    TBody Body);
