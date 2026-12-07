using System.Diagnostics;
using System.Text;
using Happymeal.Messaging;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class PublishingTests(RabbitMqFixture rabbitMq) : IClassFixture<RabbitMqFixture>
{
    private const string MessageType = "recipe.changed";
    private const int MaxBodyBytes = 16 * 1024 * 1024;

    // A text body is serialized with two quotes around it.
    private const int QuoteBytes = 2;

    [Fact]
    public async Task PublishAsync_WhenBrokerIsAvailable_ShouldDeliverPersistentMessageWithContractProperties()
    {
        // Arrange
        var queue = await rabbitMq.DeclareQueueAsync(MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var message = CreateMessage(new { RecipeId = "a", HouseholdId = "b" });

        // Act
        var result = await publisher.PublishAsync(message, TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.Published);

        var delivered = await GetMessageAsync(queue);
        delivered.RoutingKey.Should().Be(MessageType);
        delivered.Exchange.Should().Be("happymeal.events");

        var properties = delivered.BasicProperties;
        properties.MessageId.Should().Be(message.MessageId.ToString());
        properties.Type.Should().Be(MessageType);
        properties.CorrelationId.Should().Be(message.CorrelationId.ToString());
        properties.ContentType.Should().Be("application/json");
        properties.DeliveryMode.Should().Be(DeliveryModes.Persistent);
        properties.Headers.Should().ContainKey("schema-version").WhoseValue.Should().Be(1);

        var body = Encoding.UTF8.GetString(delivered.Body.Span);
        body.Should().Be("""{"recipeId":"a","householdId":"b"}""");
    }

    [Fact]
    public async Task PublishAsync_WhenBrokerStopsAndStartsAgain_ShouldFailAsTemporaryAndThenDeliverAgain()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var queue = await rabbitMq.DeclareQueueAsync(MessageType);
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
        var message = CreateMessage(new string('a', MaxBodyBytes - QuoteBytes));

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
        var queue = await rabbitMq.DeclareQueueAsync(MessageType);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();
        var tooLarge = CreateMessage(new string('a', MaxBodyBytes - QuoteBytes + 1));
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

    private static OutgoingMessage CreateMessage(object body)
    {
        return new OutgoingMessage(
            MessageId: Guid.CreateVersion7(),
            Type: MessageType,
            SchemaVersion: 1,
            CorrelationId: Guid.NewGuid(),
            Body: body);
    }

    private static async Task<PublishResult> PublishUntilPublishedAsync(
        IMessagePublisher publisher,
        OutgoingMessage message)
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
