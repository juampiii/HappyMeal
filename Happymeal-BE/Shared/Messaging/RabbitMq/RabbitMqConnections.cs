using Happymeal.Messaging.Configuration;
using RabbitMQ.Client;

namespace Happymeal.Messaging.RabbitMq;

/// <summary>What the publisher and the consumers do alike. Both reconnect by themselves.</summary>
internal static class RabbitMqConnections
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    public static ConnectionFactory CreateFactory(MessagingOptions options)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.Host!,
            Port = options.Port,
            AutomaticRecoveryEnabled = false
        };
        if (!string.IsNullOrEmpty(options.Username))
        {
            factory.UserName = options.Username;
        }

        if (!string.IsNullOrEmpty(options.Password))
        {
            factory.Password = options.Password;
        }

        return factory;
    }

    /// <summary>Opens a channel that waits for publisher confirmations and declares the exchange.</summary>
    public static async Task<IChannel> CreateChannelAsync(
        IConnection connection,
        CancellationToken cancellationToken)
    {
        var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await channel.ExchangeDeclareAsync(
            MessagingTopology.Exchange,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        return channel;
    }

    public static async Task CloseAsync(
        IConnection connection,
        IChannel? channel)
    {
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
