using System.Text.Json;
using Happymeal.Common.IntegrationEvents;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Messaging;

internal sealed class Outbox<TDbContext>(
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
