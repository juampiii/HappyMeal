using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Correlation;
using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.RabbitMq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Happymeal.Messaging.Consuming;

/// <summary>
/// Consumes one queue, one message at a time, and connects again whenever the connection is lost. A message
/// is acknowledged only after its effect is committed or after it is stored in the failed-message queue.
/// Retries are counted in memory, so a message delivered again starts with all of them. Each attempt has a
/// time limit. A message that cannot be read is moved to the failed-message queue at once, without any attempt.
/// While the database cannot be reached after a failed attempt, the message waits, unacknowledged and with no
/// limit, and that failure uses no retry.
/// A message that carries a <c>traceparent</c> header is handled inside one span, a child of the publishing span, with
/// one child span for each attempt. A message that is delivered again starts a new handling span, a child of the same
/// publishing span, so a retried or late message stays in the trace of its publication. A message without a readable
/// header is handled without any span.
/// </summary>
internal sealed class RabbitMqConsumer<TDbContext, TEvent, THandler>(
    ConsumerEndpoint endpoint,
    IOptions<MessagingOptions> options,
    IServiceScopeFactory scopeFactory,
    ILogger<RabbitMqConsumer<TDbContext, TEvent, THandler>> logger) : BackgroundService
    where TDbContext : DbContext
    where TEvent : IIntegrationEvent
    where THandler : class, IMessageHandler<TEvent>
{
    private const int MaxRetries = 5;

    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DatabaseCheckTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DatabaseCheckDelay = TimeSpan.FromSeconds(5);

    private readonly MessagingOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_options.Host))
        {
            logger.LogWarning("Messaging is not configured, so queue {Queue} is not consumed.", endpoint.Queue);
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (Exception exception)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    return;
                }

                logger.LogWarning(
                    exception,
                    "Stopped consuming queue {Queue}. Connecting again in {Delay}.",
                    endpoint.Queue,
                    ReconnectDelay);
            }

            await Task.Delay(ReconnectDelay, stoppingToken);
        }
    }

    /// <summary>Runs until the connection or the consumer is lost, or the host stops. It ends by throwing.</summary>
    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        // Cancelled when this connection is no longer useful. It is not disposed because a late shutdown
        // event may still cancel it.
        var session = new CancellationTokenSource();
        await using var stopping = stoppingToken.Register(() => session.Cancel());

        var connection = await RabbitMqConnections.CreateFactory(_options).CreateConnectionAsync(session.Token);
        IChannel? channel = null;
        try
        {
            channel = await RabbitMqConnections.CreateChannelAsync(connection, session.Token);
            // CancelAsync keeps the work that follows off the thread of the client that raises the event.
            channel.ChannelShutdownAsync += (_, _) =>
            {
                _ = session.CancelAsync();
                return Task.CompletedTask;
            };
            await DeclareQueuesAsync(channel, session.Token);

            var deliveries = Channel.CreateUnbounded<Delivery>();
            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += (_, received) =>
            {
                // The body is only valid during this event.
                deliveries.Writer.TryWrite(new Delivery(
                    received.DeliveryTag,
                    new BasicProperties(received.BasicProperties),
                    received.Body.ToArray()));
                return Task.CompletedTask;
            };
            // The broker cancels the consumer when, for example, its queue is deleted.
            consumer.UnregisteredAsync += (_, _) =>
            {
                _ = session.CancelAsync();
                return Task.CompletedTask;
            };

            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, session.Token);
            await channel.BasicConsumeAsync(endpoint.Queue, autoAck: false, consumer, session.Token);
            logger.LogInformation("Consuming queue {Queue}.", endpoint.Queue);

            await foreach (var delivery in deliveries.Reader.ReadAllAsync(session.Token))
            {
                await ProcessAsync(channel, delivery, session.Token);
            }
        }
        finally
        {
            await RabbitMqConnections.CloseAsync(connection, channel);
        }
    }

    private async Task DeclareQueuesAsync(
        IChannel channel,
        CancellationToken cancellationToken)
    {
        string[] queues = [endpoint.Queue, MessagingTopology.FailedQueue(endpoint.Queue)];
        foreach (var queue in queues)
        {
            await channel.QueueDeclareAsync(
                queue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                cancellationToken: cancellationToken);
        }

        await channel.QueueBindAsync(
            endpoint.Queue,
            MessagingTopology.Exchange,
            routingKey: endpoint.MessageType,
            cancellationToken: cancellationToken);
    }

    private async Task ProcessAsync(
        IChannel channel,
        Delivery delivery,
        CancellationToken cancellationToken)
    {
        // The property as it came: a message whose id cannot be read is still logged with it.
        using var logScope = logger.BeginCorrelationScope(delivery.Properties.CorrelationId);
        // While it lives it is the current activity, so the database spans and the logs of the handler belong to it.
        using var handling = StartHandlingSpan(delivery);

        // Read once, before the attempts: what cannot be read now never will, so it is not retried.
        IncomingMessage<TEvent> message;
        try
        {
            message = Read(delivery);
        }
        catch (Exception exception)
        {
            MessagingTelemetry.RecordError(handling, exception);
            logger.LogError(
                exception,
                "Message {MessageId} of queue {Queue} (correlation {CorrelationId}) cannot be read. Moving it to the failed-message queue.",
                delivery.Properties.MessageId,
                endpoint.Queue,
                delivery.Properties.CorrelationId);
            await MoveToFailedQueueAsync(channel, delivery, cancellationToken);
            await channel.BasicAckAsync(delivery.Tag, multiple: false, cancellationToken);
            return;
        }

        var retry = 0;
        while (true)
        {
            try
            {
                await HandleAttemptAsync(message, handling, retry + 1, cancellationToken);
                logger.LogInformation(
                    "Message {MessageId} of queue {Queue} (correlation {CorrelationId}) was processed.",
                    delivery.Properties.MessageId,
                    endpoint.Queue,
                    delivery.Properties.CorrelationId);
                break;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Checked before the failure is counted, also the last one: without its database no message can work.
                if (!await CanReachDatabaseAsync(cancellationToken))
                {
                    logger.LogWarning(
                        exception,
                        "Message {MessageId} of queue {Queue} (correlation {CorrelationId}) failed and the database cannot be reached. Waiting for it without using retries.",
                        delivery.Properties.MessageId,
                        endpoint.Queue,
                        delivery.Properties.CorrelationId);
                    await WaitForDatabaseAsync(cancellationToken);
                    logger.LogInformation(
                        "The database can be reached again. Processing message {MessageId} of queue {Queue} (correlation {CorrelationId}).",
                        delivery.Properties.MessageId,
                        endpoint.Queue,
                        delivery.Properties.CorrelationId);
                    continue;
                }

                if (retry == MaxRetries)
                {
                    MessagingTelemetry.RecordError(handling, exception);
                    logger.LogError(
                        exception,
                        "Message {MessageId} of queue {Queue} (correlation {CorrelationId}) failed after {Retries} retries. Moving it to the failed-message queue.",
                        delivery.Properties.MessageId,
                        endpoint.Queue,
                        delivery.Properties.CorrelationId,
                        MaxRetries);
                    await MoveToFailedQueueAsync(channel, delivery, cancellationToken);
                    break;
                }

                var delay = _options.RetryBaseDelay * Math.Pow(2, retry);
                logger.LogWarning(
                    exception,
                    "Message {MessageId} of queue {Queue} (correlation {CorrelationId}) failed. Retrying in {Delay}.",
                    delivery.Properties.MessageId,
                    endpoint.Queue,
                    delivery.Properties.CorrelationId,
                    delay);
                await Task.Delay(delay, cancellationToken);
                retry++;
            }
        }

        await channel.BasicAckAsync(delivery.Tag, multiple: false, cancellationToken);
    }

    private async Task WaitForDatabaseAsync(CancellationToken cancellationToken)
    {
        do
        {
            await Task.Delay(DatabaseCheckDelay, cancellationToken);
        }
        while (!await CanReachDatabaseAsync(cancellationToken));
    }

    /// <summary>
    /// Whether the database of the consumer answers. A check that passes its time limit means that it does not.
    /// It queries the connection of the context itself: through Entity Framework, the retrying execution strategy
    /// and the command logging would write lines on every check.
    /// </summary>
    private async Task<bool> CanReachDatabaseAsync(CancellationToken cancellationToken)
    {
        // The spans of the check are not part of the trace of the message. The caller keeps its current activity,
        // because this change does not leave an asynchronous method.
        Activity.Current = null;
        using var check = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        check.CancelAfter(DatabaseCheckTimeout);
        var reachable = false;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<TDbContext>();
            var connection = context.Database.GetDbConnection();
            await connection.OpenAsync(check.Token);
            // A query, because opening may only take from the pool a connection that is already broken.
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(check.Token);
            reachable = true;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // An expired or failed check: the database does not answer.
        }

        // A check that the host interrupted says nothing about the database.
        cancellationToken.ThrowIfCancellationRequested();

        return reachable;
    }

    /// <summary>The handling span of the message, a child of the publishing span. Null without a readable context.</summary>
    private Activity? StartHandlingSpan(Delivery delivery)
    {
        if (!MessagingTelemetry.TryReadTraceParent(delivery.Properties.Headers, out var publishing))
        {
            return null;
        }

        var activity = MessagingTelemetry.Source.StartActivity(
            $"{endpoint.MessageType} process",
            ActivityKind.Consumer,
            publishing);
        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag("messaging.system", "rabbitmq");
            activity.SetTag("messaging.operation.name", "process");
            activity.SetTag("messaging.destination.name", endpoint.Queue);
            activity.SetTag("messaging.rabbitmq.destination.routing_key", endpoint.MessageType);
            activity.SetTag("messaging.message.id", delivery.Properties.MessageId);
            activity.SetTag("messaging.message.conversation_id", delivery.Properties.CorrelationId);
        }

        return activity;
    }

    /// <summary>
    /// One attempt inside its own span, a child of the handling span. An attempt that fails is an error span and the
    /// exception goes on to the retry code. An attempt that the host interrupts is not a failure.
    /// </summary>
    private async Task HandleAttemptAsync(
        IncomingMessage<TEvent> message,
        Activity? handling,
        int attemptNumber,
        CancellationToken cancellationToken)
    {
        // Without a handling span there is no trace to join, and an attempt span would start a new one.
        using var attemptSpan = handling is null
            ? null
            : MessagingTelemetry.Source.StartActivity($"{endpoint.MessageType} attempt", ActivityKind.Internal);
        attemptSpan?.SetTag("happymeal.messaging.attempt", attemptNumber);

        try
        {
            await HandleOnceAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            MessagingTelemetry.RecordError(attemptSpan, exception);
            throw;
        }
    }

    private async Task HandleOnceAsync(
        IncomingMessage<TEvent> message,
        CancellationToken cancellationToken)
    {
        // Cancelled by the time limit of this attempt, or with the session.
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(_options.HandlerTimeout);
        try
        {
            await CommitEffectAsync(message, attempt.Token);
        }
        catch (Exception exception) when (attempt.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"The attempt passed its time limit of {_options.HandlerTimeout}.", exception);
        }
    }

    private async Task CommitEffectAsync(
        IncomingMessage<TEvent> message,
        CancellationToken cancellationToken)
    {
        await using var strategyScope = scopeFactory.CreateAsyncScope();
        var strategy = strategyScope.ServiceProvider.GetRequiredService<TDbContext>()
            .Database.CreateExecutionStrategy();

        // A context with a retrying execution strategy only accepts a transaction inside it.
        await strategy.ExecuteAsync(
            async token =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                // What the handler queues in the outbox belongs to the same action as this message.
                scope.ServiceProvider.GetRequiredService<CorrelationContext>().CorrelationId = message.CorrelationId;
                var context = scope.ServiceProvider.GetRequiredService<TDbContext>();
                await using var transaction = await context.Database.BeginTransactionAsync(token);

                var processed = await context.Set<InboxMessage>().AnyAsync(
                    inbox => inbox.MessageId == message.MessageId && inbox.Queue == endpoint.Queue,
                    token);
                if (processed)
                {
                    return;
                }

                var handler = scope.ServiceProvider.GetRequiredService<THandler>();
                await handler.HandleAsync(message, token);
                // A handler may return after its token was cancelled. Nothing of it is committed then.
                token.ThrowIfCancellationRequested();

                context.Set<InboxMessage>().Add(new InboxMessage
                {
                    MessageId = message.MessageId,
                    Queue = endpoint.Queue,
                    ProcessedOnUtc = DateTime.UtcNow
                });
                await context.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            },
            cancellationToken);
    }

    /// <summary>The message of the delivery. It throws, whatever the exception, when the message cannot be read.</summary>
    private static IncomingMessage<TEvent> Read(Delivery delivery)
    {
        var properties = delivery.Properties;
        // The type comes from the property: a message moved back to the queue has the queue as routing key.
        return new IncomingMessage<TEvent>(
            MessageId: Guid.Parse(properties.MessageId!),
            Type: string.IsNullOrWhiteSpace(properties.Type)
                ? throw new FormatException("The message has no type.")
                : properties.Type,
            SchemaVersion: ReadSchemaVersion(properties),
            CorrelationId: Guid.Parse(properties.CorrelationId!),
            Body: JsonSerializer.Deserialize<TEvent>(delivery.Body, JsonSerializerOptions.Web)
                ?? throw new JsonException("The body of the message is null."));
    }

    private static int ReadSchemaVersion(BasicProperties properties)
    {
        // Only integers: a conversion would read a null as 0, and a boolean or a fraction as a number.
        object? value = null;
        properties.Headers?.TryGetValue(MessagingTopology.SchemaVersionHeader, out value);

        return value is sbyte or byte or short or ushort or int or uint or long
            ? Convert.ToInt32(value)
            : throw new FormatException($"The message has no integer {MessagingTopology.SchemaVersionHeader} header.");
    }

    private async Task MoveToFailedQueueAsync(
        IChannel channel,
        Delivery delivery,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PublishTimeout);

        delivery.Properties.DeliveryMode = DeliveryModes.Persistent;
        // The default exchange routes to the queue named by the routing key. Mandatory makes a missing queue
        // fail the publish, so the message is not acknowledged and lost.
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: MessagingTopology.FailedQueue(endpoint.Queue),
            mandatory: true,
            delivery.Properties,
            delivery.Body,
            timeout.Token);
    }

    private sealed record Delivery(
        ulong Tag,
        BasicProperties Properties,
        byte[] Body);
}
