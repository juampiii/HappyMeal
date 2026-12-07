namespace Happymeal.Messaging;

internal sealed record ConsumerEndpoint(
    string Queue,
    string MessageType);
