namespace Happymeal.Messaging.Consuming;

internal sealed record ConsumerEndpoint(
    string Queue,
    string MessageType);
