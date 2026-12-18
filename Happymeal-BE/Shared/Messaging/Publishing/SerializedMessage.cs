namespace Happymeal.Messaging.Publishing;

/// <summary>
/// An integration event as it goes to the broker. It is internal so that only the library can publish a body
/// that is already serialized. <paramref name="TraceParent"/> is the W3C context that goes in the
/// <c>traceparent</c> header; without it the message is sent without that header.
/// </summary>
internal sealed record SerializedMessage(
    Guid MessageId,
    string Type,
    int SchemaVersion,
    Guid CorrelationId,
    byte[] Body,
    string? TraceParent = null);
