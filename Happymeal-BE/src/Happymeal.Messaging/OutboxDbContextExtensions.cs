using System.Text.Json;
using Happymeal.Common.IntegrationEvents;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging;

public static class OutboxDbContextExtensions
{
    extension(DbContext context)
    {
        /// <summary>
        /// Adds an integration event to the outbox without saving: it is stored, as it is now, by the next save of
        /// the context, together with the change that caused it. The model must include the outbox
        /// (<see cref="OutboxModelBuilderExtensions.AddOutbox"/>). Returns the id of the message.
        /// </summary>
        public Guid AddToOutbox<TEvent>(
            TEvent integrationEvent,
            Guid correlationId,
            DateTimeOffset occurredOn)
            where TEvent : IIntegrationEvent
        {
            var message = OutboxMessage.Create(
                type: TEvent.MessageType,
                schemaVersion: TEvent.SchemaVersion,
                payload: JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web),
                correlationId: correlationId,
                occurredOn: occurredOn);
            context.Set<OutboxMessage>().Add(message);

            return message.Id;
        }
    }
}
