using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Messaging.Publishing;

public interface IMessagePublisher
{
    /// <summary>
    /// Publishes a persistent message and waits for the broker confirmation. A message whose confirmation
    /// was lost may have arrived, so publishing it again can deliver it twice.
    /// </summary>
    Task<PublishResult> PublishAsync<TEvent>(
        OutgoingMessage<TEvent> message,
        CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent;
}
