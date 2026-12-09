using System.Net;
using System.Net.Sockets;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.RabbitMq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    private const string Username = "happymeal";
    private const string Password = "happymeal-tests";

    // Fixed, because a random port changes when the container is stopped and started again.
    private readonly int _port = GetFreePort();

    public RabbitMqFixture()
    {
        Container = new RabbitMqBuilder("rabbitmq:4.4.1-management-alpine")
            .WithUsername(Username)
            .WithPassword(Password)
            .WithPortBinding(_port, RabbitMqBuilder.RabbitMqPort)
            .Build();
    }

    public RabbitMqContainer Container { get; }

    public async ValueTask InitializeAsync()
    {
        await Container.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Container.DisposeAsync();
    }

    /// <summary>The configuration that a service needs to reach this broker.</summary>
    public Dictionary<string, string?> CreateSettings()
    {
        return new Dictionary<string, string?>
        {
            ["Messaging:Host"] = Container.Hostname,
            ["Messaging:Port"] = _port.ToString(),
            ["Messaging:Username"] = Username,
            ["Messaging:Password"] = Password
        };
    }

    public ServiceProvider CreateServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(CreateSettings())
            .Build();

        return new ServiceCollection()
            .AddMessagePublisher(configuration)
            .BuildServiceProvider();
    }

    public async Task<IConnection> ConnectAsync()
    {
        var factory = new ConnectionFactory
        {
            HostName = Container.Hostname,
            Port = _port,
            UserName = Username,
            Password = Password
        };

        return await factory.CreateConnectionAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Declares a durable queue bound as a consumer of the message type would, and returns its name.</summary>
    public async Task<string> DeclareQueueAsync(string messageType)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var queue = $"tests.{Guid.NewGuid():N}";

        await using var connection = await ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(
            MessagingTopology.Exchange,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(
            queue,
            MessagingTopology.Exchange,
            routingKey: messageType,
            cancellationToken: cancellationToken);

        return queue;
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
