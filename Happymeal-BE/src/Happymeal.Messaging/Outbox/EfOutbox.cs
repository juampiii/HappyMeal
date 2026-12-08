using System.Text.Json;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Correlation;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging.Outbox;

internal sealed class EfOutbox<TDbContext>(
    TDbContext context,
    ICorrelationContext correlationContext) : IOutbox<TDbContext>
    where TDbContext : DbContext
{
    public Guid Add<TEvent>(
        TEvent integrationEvent,
        DateTimeOffset occurredOn)
        where TEvent : IIntegrationEvent
    {
        var message = OutboxMessage.Create(
            type: TEvent.MessageType,
            schemaVersion: TEvent.SchemaVersion,
            payload: JsonSerializer.Serialize(integrationEvent, JsonSerializerOptions.Web),
            correlationId: correlationContext.CorrelationId,
            occurredOn: occurredOn);
        context.Set<OutboxMessage>().Add(message);

        return message.Id;
    }
}
