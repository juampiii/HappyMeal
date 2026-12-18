using System.Diagnostics;
using System.Text;
using Happymeal.Messaging.Publishing;
using Happymeal.Messaging.RabbitMq;
using Happymeal.Testing;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class PublishingTests(RabbitMqFixture rabbitMq) : IClassFixture<RabbitMqFixture>
{
    private const int MaxBodyBytes = 16 * 1024 * 1024;

    // What the JSON of a probe event has around its value.
    private const int EnvelopeBytes = 12;

    [Fact]
    public async Task PublishAsync_WhenBrokerIsAvailable_ShouldDeliverPersistentMessageWithContractProperties()
    {
        // Arrange
        var queue = await rabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var message = CreateMessage("a");

        // Act
        var result = await publisher.PublishAsync(message, TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.Published);

        var delivered = await GetMessageAsync(queue);
        delivered.RoutingKey.Should().Be("tests.probe");
        delivered.Exchange.Should().Be("happymeal.events");

        var properties = delivered.BasicProperties;
        properties.MessageId.Should().Be(message.MessageId.ToString());
        properties.Type.Should().Be("tests.probe");
        properties.CorrelationId.Should().Be(message.CorrelationId.ToString());
        properties.ContentType.Should().Be("application/json");
        properties.DeliveryMode.Should().Be(DeliveryModes.Persistent);
        properties.Headers.Should().ContainKey("schema-version").WhoseValue.Should().Be(2);

        var body = Encoding.UTF8.GetString(delivered.Body.Span);
        body.Should().Be("""{"value":"a"}""");
    }

    [Fact]
    public async Task PublishAsync_WhenBrokerStopsAndStartsAgain_ShouldFailAsTemporaryAndThenDeliverAgain()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var queue = await rabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var before = CreateMessage("before");
        var during = CreateMessage("during");
        var after = CreateMessage("after");
        var beforeResult = await publisher.PublishAsync(before, cancellationToken);

        // Act
        await rabbitMq.Container.StopAsync(cancellationToken);
        var duringResult = await publisher.PublishAsync(during, cancellationToken);
        await rabbitMq.Container.StartAsync(cancellationToken);
        var afterResult = await PublishUntilPublishedAsync(publisher, after);

        // Assert
        beforeResult.Status.Should().Be(PublishStatus.Published);
        duringResult.Status.Should().Be(PublishStatus.TemporaryFailure);
        duringResult.Error.Should().NotBeNullOrEmpty();
        afterResult.Status.Should().Be(PublishStatus.Published);

        // The message published before the restart is persistent, so it is still there.
        var first = await GetMessageAsync(queue);
        var second = await GetMessageAsync(queue);
        first.BasicProperties.MessageId.Should().Be(before.MessageId.ToString());
        second.BasicProperties.MessageId.Should().Be(after.MessageId.ToString());
    }

    [Fact]
    public async Task PublishAsync_WhenBrokerBlocksPublishers_ShouldFailAsTemporary()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        await SetMemoryHighWatermarkAsync("0");

        try
        {
            // Act
            var result = await publisher.PublishAsync(CreateMessage("blocked"), cancellationToken);

            // Assert
            result.Status.Should().Be(PublishStatus.TemporaryFailure);
        }
        finally
        {
            await SetMemoryHighWatermarkAsync("0.6");
        }

        var recovered = await PublishUntilPublishedAsync(publisher, CreateMessage("unblocked"));
        recovered.Status.Should().Be(PublishStatus.Published);
    }

    [Fact]
    public async Task PublishAsync_WhenBodyIsAtTheSizeLimit_ShouldBeAcceptedByTheBroker()
    {
        // Arrange
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var message = CreateMessage(new string('a', MaxBodyBytes - EnvelopeBytes));

        // Act
        var result = await publisher.PublishAsync(message, TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.Published);
    }

    [Fact]
    public async Task PublishAsync_WhenBodyIsOverTheSizeLimit_ShouldFailAsPermanentAndKeepPublishing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var queue = await rabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var tooLarge = CreateMessage(new string('a', MaxBodyBytes - EnvelopeBytes + 1));
        var next = CreateMessage("next");

        // Act
        var tooLargeResult = await publisher.PublishAsync(tooLarge, cancellationToken);
        var nextResult = await publisher.PublishAsync(next, cancellationToken);

        // Assert
        tooLargeResult.Status.Should().Be(PublishStatus.PermanentFailure);
        tooLargeResult.Error.Should().NotBeNullOrEmpty();
        nextResult.Status.Should().Be(PublishStatus.Published);

        var delivered = await GetMessageAsync(queue);
        delivered.BasicProperties.MessageId.Should().Be(next.MessageId.ToString());
    }

    [Fact]
    public async Task PublishAsync_WhenTheMessageHasATraceParent_ShouldSendItAsTheTraceparentHeader()
    {
        // Arrange
        var queue = await rabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        const string traceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
        var message = CreateMessage("a") with { TraceParent = traceParent };

        // Act
        var result = await publisher.PublishAsync(message, TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.Published);
        var headers = (await GetMessageAsync(queue)).BasicProperties.Headers!;
        Encoding.UTF8.GetString((byte[])headers[MessagingTopology.TraceParentHeader]!).Should().Be(traceParent);
        headers.Should().ContainKey(MessagingTopology.SchemaVersionHeader).WhoseValue.Should().Be(2);
    }

    [Fact]
    public async Task PublishAsync_WhenTheMessageHasNoTraceParent_ShouldSendNoTraceparentHeader()
    {
        // Arrange
        var queue = await rabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();

        // Act
        var result = await publisher.PublishAsync(CreateMessage("a"), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.Published);
        var headers = (await GetMessageAsync(queue)).BasicProperties.Headers!;
        headers.Should().NotContainKey(MessagingTopology.TraceParentHeader);
        headers.Should().ContainKey(MessagingTopology.SchemaVersionHeader);
    }

    private static OutgoingMessage<ProbeEvent> CreateMessage(string value)
    {
        return new OutgoingMessage<ProbeEvent>(
            MessageId: Guid.CreateVersion7(),
            CorrelationId: Guid.NewGuid(),
            Body: new ProbeEvent(value));
    }

    private static async Task<PublishResult> PublishUntilPublishedAsync(
        IMessagePublisher publisher,
        OutgoingMessage<ProbeEvent> message)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var elapsed = Stopwatch.StartNew();
        var result = await publisher.PublishAsync(message, cancellationToken);
        while (result.Status != PublishStatus.Published && elapsed.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            result = await publisher.PublishAsync(message, cancellationToken);
        }

        return result;
    }

    private async Task<BasicGetResult> GetMessageAsync(string queue)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var result = await channel.BasicGetAsync(queue, autoAck: true, cancellationToken);
        result.Should().NotBeNull();

        return result!;
    }

    private async Task SetMemoryHighWatermarkAsync(string fraction)
    {
        var result = await rabbitMq.Container.ExecAsync(
            ["rabbitmqctl", "set_vm_memory_high_watermark", fraction],
            TestContext.Current.CancellationToken);
        result.ExitCode.Should().Be(0, result.Stderr);
    }
}
