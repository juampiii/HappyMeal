namespace Happymeal.Messaging;

public interface IMessageHandler<TBody>
{
    /// <summary>
    /// Applies the effect of a message. It runs in a scope and in a database transaction of its own: what it
    /// changes through the context of the consumer is committed together with the inbox entry, and the
    /// context is saved after it returns. An exception rolls everything back and the message is retried.
    /// Effects outside that database are not rolled back.
    /// </summary>
    Task HandleAsync(
        IncomingMessage<TBody> message,
        CancellationToken cancellationToken);
}
