namespace Happymeal.Messaging;

/// <summary>A message to publish. <paramref name="Body"/> is sent as camelCase JSON.</summary>
public sealed record OutgoingMessage(
    Guid MessageId,
    string Type,
    int SchemaVersion,
    Guid CorrelationId,
    object Body);
