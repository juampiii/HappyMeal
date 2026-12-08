namespace Happymeal.Messaging.Publishing;

/// <summary>
/// An integration event as it goes to the broker. It is internal so that only the library can publish a body
/// that is already serialized.
/// </summary>
internal sealed record SerializedMessage(
    Guid MessageId,
    string Type,
    int SchemaVersion,
    Guid CorrelationId,
    byte[] Body);
