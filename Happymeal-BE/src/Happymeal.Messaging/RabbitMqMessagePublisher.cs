using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Happymeal.Messaging;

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
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    private readonly MessagingOptions _options = options.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task<PublishResult> PublishAsync(
        OutgoingMessage message,
        CancellationToken cancellationToken = default)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message.Body, message.Body.GetType(), JsonSerializerOptions.Web);
        if (body.Length > MaxBodyBytes)
        {
            return new PublishResult(
                PublishStatus.PermanentFailure,
                $"The body of message {message.MessageId} has {body.Length} bytes and the limit is {MaxBodyBytes}.");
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
                body,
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

    private static BasicProperties CreateProperties(OutgoingMessage message)
    {
        return new BasicProperties
        {
            MessageId = message.MessageId.ToString(),
            Type = message.Type,
            CorrelationId = message.CorrelationId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Headers = new Dictionary<string, object?>
            {
                [MessagingTopology.SchemaVersionHeader] = message.SchemaVersion
            }
        };
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await DisconnectAsync();

        var factory = new ConnectionFactory
        {
            HostName = _options.Host!,
            Port = _options.Port,
            // This class reconnects on the next publish.
            AutomaticRecoveryEnabled = false
        };
        if (!string.IsNullOrEmpty(_options.Username))
        {
            factory.UserName = _options.Username;
        }

        if (!string.IsNullOrEmpty(_options.Password))
        {
            factory.Password = _options.Password;
        }

        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await _channel.ExchangeDeclareAsync(
            MessagingTopology.Exchange,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        return _channel;
    }

    private async Task DisconnectAsync()
    {
        var connection = _connection;
        var channel = _channel;
        _connection = null;
        _channel = null;

        if (connection is null)
        {
            return;
        }

        try
        {
            // The connection goes first: closing a channel waits for a broker that may not answer.
            await connection.AbortAsync(CloseTimeout);
            if (channel is not null)
            {
                await channel.DisposeAsync();
            }

            await connection.DisposeAsync();
        }
        catch (Exception)
        {
            // The connection is being thrown away, so there is nothing to recover.
        }
    }
}
