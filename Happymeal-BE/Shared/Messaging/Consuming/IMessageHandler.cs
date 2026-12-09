using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Correlation;

namespace Happymeal.Messaging.Consuming;

public interface IMessageHandler<TEvent>
    where TEvent : IIntegrationEvent
{
    /// <summary>
    /// Applies the effect of a message. It runs in a scope and in a database transaction of its own: what it
    /// changes through the context of the consumer is committed together with the inbox entry, and the
    /// context is saved after it returns. An exception rolls everything back and the message is retried.
    /// Effects outside that database are not rolled back. <see cref="ICorrelationContext"/> of the scope holds
    /// the correlation id of the message.
    /// </summary>
    /// <remarks>
    /// <paramref name="cancellationToken"/> is cancelled when the attempt passes its time limit
    /// (<c>Messaging:HandlerTimeout</c>) or when the consumer stops. Pass it on to everything that waits:
    /// cancellation is cooperative, so a handler that ignores it is not interrupted.
    /// </remarks>
    Task HandleAsync(
        IncomingMessage<TEvent> message,
        CancellationToken cancellationToken);
}
