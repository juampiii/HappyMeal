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
    Task HandleAsync(
        IncomingMessage<TEvent> message,
        CancellationToken cancellationToken);
}
