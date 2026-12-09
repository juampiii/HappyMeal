using System.Diagnostics;
using Happymeal.Common.IntegrationEvents;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Consuming;
using Happymeal.Messaging.Outbox;
using Happymeal.Messaging.Publishing;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class ConsumerCorrelationTests(
    RabbitMqFixture rabbitMq,
    ConsumerDatabaseFixture database) : IClassFixture<RabbitMqFixture>, IClassFixture<ConsumerDatabaseFixture>
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consumer_WhenItsHandlerQueuesAnEvent_ShouldKeepTheCorrelationIdOfTheMessage()
    {
        // Arrange
        var relayedQueue = await rabbitMq.DeclareQueueAsync(RelayedEvent.MessageType);
        var service = $"tests-{Guid.NewGuid():N}";
        using var logs = new CapturedLogs();
        using var host = await StartServiceAsync(service, logs);
        var message = new OutgoingMessage<ProbeEvent>(
            MessageId: Guid.CreateVersion7(),
            CorrelationId: Guid.NewGuid(),
            Body: new ProbeEvent("relay me"));

        // Act
        await using var publisherServices = rabbitMq.CreateServices();
        var publisher = publisherServices.GetRequiredService<IMessagePublisher>();
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
        // The queue of the consumer must exist before publishing, or the message is dropped.
        await WaitUntilAsync(
            () => IsConsumedAsync(connection, $"{service}.{ProbeEvent.MessageType.Replace('.', '-')}"),
            "the consumer");
        var published = await publisher.PublishAsync(message, CancellationToken);

        BasicGetResult? relayed = null;
        await WaitUntilAsync(
            async () => (relayed = await channel.BasicGetAsync(relayedQueue, autoAck: true, CancellationToken)) is not null,
            "the relayed message");
        var publishedLog = $"Outbox message {relayed!.BasicProperties.MessageId}";
        await WaitUntilAsync(
            () => Task.FromResult(logs.Contains(publishedLog, message.CorrelationId)),
            "the log of the dispatcher");
        await host.StopAsync(CancellationToken);

        // Assert
        published.Status.Should().Be(PublishStatus.Published);
        relayed.BasicProperties.CorrelationId.Should().Be(message.CorrelationId.ToString());
        logs.Contains($"Relaying {message.MessageId}", message.CorrelationId).Should().BeTrue();
        logs.Contains($"Message {message.MessageId}", message.CorrelationId).Should().BeTrue();
    }

    private static async Task<bool> IsConsumedAsync(
        IConnection connection,
        string queue)
    {
        // A channel is closed by the broker when the queue does not exist yet.
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
        try
        {
            return (await channel.QueueDeclarePassiveAsync(queue, CancellationToken)).ConsumerCount == 1;
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            return false;
        }
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!await condition())
        {
            elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(1), $"waiting for {description}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        }
    }

    /// <summary>A service that consumes the probe messages and publishes what their handler queues.</summary>
    private async Task<IHost> StartServiceAsync(
        string service,
        CapturedLogs logs)
    {
        var settings = rabbitMq.CreateSettings();
        settings["Outbox:PollInterval"] = TimeSpan.FromSeconds(1).ToString();

        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.AddProvider(logs);
        builder.Services.AddDbContext<ConsumerDbContext>(options => options.UseNpgsql(database.ConnectionString));
        builder.Services.AddOutboxDispatcher<ConsumerDbContext>(builder.Configuration);
        builder.Services.AddMessageConsumer<ConsumerDbContext, ProbeEvent, RelayHandler>(builder.Configuration, service);

        var host = builder.Build();
        await host.StartAsync(CancellationToken);

        return host;
    }

    private sealed record RelayedEvent(string Value) : IIntegrationEvent
    {
        public static string MessageType => "tests.relayed";

        public static int SchemaVersion => 1;
    }

    private sealed class RelayHandler(
        IOutbox<ConsumerDbContext> outbox,
        ILogger<RelayHandler> logger) : IMessageHandler<ProbeEvent>
    {
        public Task HandleAsync(
            IncomingMessage<ProbeEvent> message,
            CancellationToken cancellationToken)
        {
            logger.LogInformation("Relaying {MessageId}.", message.MessageId);
            outbox.Add(new RelayedEvent(message.Body.Value), DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        }
    }
}
