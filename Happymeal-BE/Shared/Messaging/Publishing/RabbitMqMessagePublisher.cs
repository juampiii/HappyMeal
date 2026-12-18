using System.Text.Json;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.RabbitMq;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Happymeal.Messaging.Publishing;

/// <summary>
/// Connects on the first publish and drops the connection after any failure, so the next publish connects
/// again. Publishes one message at a time because a channel must not be shared concurrently.
/// </summary>
internal sealed class RabbitMqMessagePublisher(IOptions<MessagingOptions> options) : IMessagePublisher, IAsyncDisposable
{
    /// <summary>The default <c>max_message_size</c> of RabbitMQ 4.</summary>
    internal const int MaxBodyBytes = 16 * 1024 * 1024;

    // A broker that blocks publishers, for example under a memory alarm, never confirms.
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    private readonly MessagingOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public Task<PublishResult> PublishAsync<TEvent>(
        OutgoingMessage<TEvent> message,
        CancellationToken cancellationToken = default)
        where TEvent : IIntegrationEvent
    {
        var serialized = new SerializedMessage(
            MessageId: message.MessageId,
            Type: TEvent.MessageType,
            SchemaVersion: TEvent.SchemaVersion,
            CorrelationId: message.CorrelationId,
            Body: JsonSerializer.SerializeToUtf8Bytes(message.Body, JsonSerializerOptions.Web),
            TraceParent: message.TraceParent);

        return PublishSerializedAsync(serialized, cancellationToken);
    }

    internal async Task<PublishResult> PublishSerializedAsync(
        SerializedMessage message,
        CancellationToken cancellationToken)
    {
        if (message.Body.Length > MaxBodyBytes)
        {
            return new PublishResult(
                PublishStatus.PermanentFailure,
                $"The body of message {message.MessageId} has {message.Body.Length} bytes and the limit is {MaxBodyBytes}.");
        }

        if (string.IsNullOrWhiteSpace(_options.Host))
        {
            return new PublishResult(PublishStatus.TemporaryFailure, "Messaging is not configured.");
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(PublishTimeout);

            var channel = await GetChannelAsync(timeout.Token);
            await channel.BasicPublishAsync(
                MessagingTopology.Exchange,
                routingKey: message.Type,
                // A message that no queue is bound to is not an error: there may be no consumer yet.
                mandatory: false,
                CreateProperties(message),
                message.Body,
                timeout.Token);

            return new PublishResult(PublishStatus.Published);
        }
        catch (Exception exception)
        {
            await DisconnectAsync();
            cancellationToken.ThrowIfCancellationRequested();

            return new PublishResult(PublishStatus.TemporaryFailure, exception.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _gate.Dispose();
    }

    private static BasicProperties CreateProperties(SerializedMessage message)
    {
        var headers = new Dictionary<string, object?>
        {
            [MessagingTopology.SchemaVersionHeader] = message.SchemaVersion
        };
        if (!string.IsNullOrEmpty(message.TraceParent))
        {
            headers[MessagingTopology.TraceParentHeader] = message.TraceParent;
        }

        return new BasicProperties
        {
            MessageId = message.MessageId.ToString(),
            Type = message.Type,
            CorrelationId = message.CorrelationId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers
        };
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await DisconnectAsync();

        var factory = RabbitMqConnections.CreateFactory(_options);
        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await RabbitMqConnections.CreateChannelAsync(_connection, cancellationToken);

        return _channel;
    }

    private async Task DisconnectAsync()
    {
        var connection = _connection;
        var channel = _channel;
        _connection = null;
        _channel = null;

        if (connection is not null)
        {
            await RabbitMqConnections.CloseAsync(connection, channel);
        }
    }
}
