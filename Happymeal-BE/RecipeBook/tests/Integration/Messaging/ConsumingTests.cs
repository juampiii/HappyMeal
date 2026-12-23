using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Happymeal.Common.IntegrationEvents;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.Publishing;
using Happymeal.Messaging.RabbitMq;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class ConsumingTests(
    RabbitMqFixture rabbitMq,
    ConsumerDatabaseFixture database) : IClassFixture<RabbitMqFixture>, IClassFixture<ConsumerDatabaseFixture>
{
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    // Every test consumes as a service of its own, so it has its own queues.
    private readonly string _service = $"tests-{Guid.NewGuid():N}";
    private readonly Probe _probe = new();

    private string Queue => $"{_service}.tests-probe";

    private string FailedQueue => $"{Queue}.failed";

    [Fact]
    public async Task Consumer_WhenItWasDownAtPublishTime_ShouldReceiveTheMessageOnceItStarts()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using (var firstRun = await StartConsumerAsync())
        {
            await firstRun.StopAsync(cancellationToken);
        }

        await WaitForConsumersAsync(0);
        var message = CreateMessage("while down");
        await PublishAsync(message);

        // Act
        using var secondRun = await StartConsumerAsync();
        await WaitForEffectAsync(message.MessageId);

        // Assert
        var received = _probe.Attempts.Should().ContainSingle().Which.Message;
        received.MessageId.Should().Be(message.MessageId);
        received.Type.Should().Be("tests.probe");
        received.SchemaVersion.Should().Be(2);
        received.CorrelationId.Should().Be(message.CorrelationId);
        received.Body.Value.Should().Be("while down");
        await secondRun.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenAMessageIsDeliveredTwice_ShouldApplyItsEffectOnce()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var message = CreateMessage("twice");
        var marker = CreateMessage("marker");

        // Act
        await PublishAsync(message);
        await PublishAsync(message);
        await PublishAsync(marker);
        await WaitForEffectAsync(marker.MessageId);

        // Assert
        _probe.AttemptTimes(message.MessageId).Should().ContainSingle();
        await using var context = database.CreateContext();
        var effects = await context.Effects.CountAsync(
            effect => effect.MessageId == message.MessageId,
            TestContext.Current.CancellationToken);
        effects.Should().Be(1);
        var processed = await context.Set<InboxMessage>().CountAsync(
            inbox => inbox.MessageId == message.MessageId && inbox.Queue == Queue,
            TestContext.Current.CancellationToken);
        processed.Should().Be(1);
        await WaitForMessagesAsync(Queue, 0);
    }

    [Fact]
    public async Task Consumer_WhenAMessageAlwaysFails_ShouldSetItAsideAndProcessItAgainWhenMovedBack()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var consumer = await StartConsumerAsync();
        var failing = CreateMessage("failing");
        var next = CreateMessage("next");
        // Six attempts fail before it is set aside and five more after it is moved back. The next one works,
        // which it only gets to if the moved message has all its retries again.
        _probe.Failures["failing"] = 11;

        // Act
        await PublishAsync(failing);
        await PublishAsync(next);
        await WaitForEffectAsync(next.MessageId);

        // Assert
        var attempts = _probe.AttemptTimes(failing.MessageId);
        attempts.Should().HaveCount(6);
        for (var retry = 0; retry < 5; retry++)
        {
            var wait = attempts[retry + 1] - attempts[retry];
            // Timers can fire a few milliseconds early.
            wait.Should().BeGreaterThan((RetryBaseDelay * Math.Pow(2, retry)) - TimeSpan.FromMilliseconds(20));
        }

        (await HasEffectAsync(failing.MessageId)).Should().BeFalse();
        await WaitForMessagesAsync(FailedQueue, 1);

        // Act
        await MoveBackWithShovelAsync();
        await WaitForEffectAsync(failing.MessageId);

        // Assert
        _probe.AttemptTimes(failing.MessageId).Should().HaveCount(12);
        var moved = _probe.Attempts.Last().Message;
        moved.Type.Should().Be("tests.probe");
        moved.SchemaVersion.Should().Be(2);
        moved.CorrelationId.Should().Be(failing.CorrelationId);
        await WaitForMessagesAsync(FailedQueue, 0);
        await consumer.StopAsync(cancellationToken);
    }

    [Theory]
    [InlineData("invalid JSON")]
    [InlineData("null body")]
    [InlineData("value of the wrong type")]
    [InlineData("no message_id")]
    [InlineData("invalid message_id")]
    [InlineData("no type")]
    [InlineData("blank type")]
    [InlineData("no correlation_id")]
    [InlineData("invalid correlation_id")]
    [InlineData("no headers")]
    [InlineData("no schema-version")]
    [InlineData("null schema-version")]
    [InlineData("text schema-version")]
    [InlineData("boolean schema-version")]
    public async Task Consumer_WhenAMessageCannotBeRead_ShouldSetItAsideAtOnceAndHandleTheNextOne(string defect)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var logs = new CapturedLogs();
        // The longest delay that is allowed, so that a single retry wait is noticed.
        var longRetryDelay = TimeSpan.FromSeconds(20);
        using var consumer = await StartConsumerAsync(logs: logs, retryBaseDelay: longRetryDelay);
        var correlationId = Guid.NewGuid();
        var (sent, body) = CreateUnreadableMessage(defect, correlationId);
        var next = CreateMessage("next");

        // Act
        var elapsed = Stopwatch.StartNew();
        await PublishToQueueAsync(sent, body);
        await PublishAsync(next);
        await WaitForEffectAsync(next.MessageId);
        elapsed.Stop();

        // Assert
        elapsed.Elapsed.Should().BeLessThan(longRetryDelay, "nothing waits for a retry");
        _probe.Attempts.Should().ContainSingle().Which.Message.MessageId.Should().Be(next.MessageId);
        await WaitForMessagesAsync(FailedQueue, 1);
        await WaitForMessagesAsync(Queue, 0);
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var failed = await channel.BasicGetAsync(FailedQueue, autoAck: true, cancellationToken);
        failed.Should().NotBeNull();
        var properties = failed!.BasicProperties;
        properties.MessageId.Should().Be(sent.MessageId);
        properties.Type.Should().Be(sent.Type);
        properties.CorrelationId.Should().Be(sent.CorrelationId);
        properties.ContentType.Should().Be(sent.ContentType);
        properties.DeliveryMode.Should().Be(DeliveryModes.Persistent);
        // The client reads a text header back as bytes, and adds a header of its own to what it publishes.
        var expectedHeaders = (sent.Headers ?? new Dictionary<string, object?>()).ToDictionary(
            header => header.Key,
            header => header.Value is string text ? Encoding.UTF8.GetBytes(text) : header.Value);
        var headers = (properties.Headers ?? new Dictionary<string, object?>())
            .Where(header => !header.Key.StartsWith("x-dotnet-", StringComparison.Ordinal))
            .ToDictionary();
        headers.Should().BeEquivalentTo(expectedHeaders);
        Encoding.UTF8.GetString(failed.Body.Span).Should().Be(body);
        if (defect is not ("no correlation_id" or "invalid correlation_id"))
        {
            logs.ContainsError("cannot be read", correlationId).Should().BeTrue();
        }

        await consumer.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenAnUnreadableMessageCannotBeStored_ShouldNotAcknowledgeIt()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var consumer = await StartConsumerAsync();
        var (sent, body) = CreateUnreadableMessage("invalid JSON", Guid.NewGuid());
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        // Without its queue the publish fails. The consumer declares it again when it reconnects.
        await channel.QueueDeleteAsync(FailedQueue, cancellationToken: cancellationToken);

        // Act
        await PublishToQueueAsync(sent, body);

        // Assert
        await WaitForMessagesAsync(FailedQueue, 1);
        await WaitForMessagesAsync(Queue, 0);
        await consumer.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenTheBrokerRestarts_ShouldConsumeAgainByItself()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var consumer = await StartConsumerAsync();
        var before = CreateMessage("before restart");
        var after = CreateMessage("after restart");
        await PublishAsync(before);
        await WaitForEffectAsync(before.MessageId);

        // Act
        await rabbitMq.Container.StopAsync(cancellationToken);
        await rabbitMq.Container.StartAsync(cancellationToken);
        await PublishAsync(after);

        // Assert
        await WaitForEffectAsync(after.MessageId);
        await consumer.StopAsync(cancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Consumer_WhenAnAttemptPassesItsTimeLimit_ShouldRollItBackRetryAndSetTheMessageAside(
        bool ignoresCancellation)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        // Long enough for the handler to get to its wait before the limit, also on a busy machine.
        var handlerTimeout = TimeSpan.FromSeconds(3);
        using var consumer = await StartConsumerAsync(handlerTimeout);
        var slow = CreateMessage("slow");
        var next = CreateMessage("next");
        // A handler that heeds its token would wait for ever. One that ignores it returns normally, but late.
        var duration = ignoresCancellation ? handlerTimeout + TimeSpan.FromMilliseconds(500) : System.Threading.Timeout.InfiniteTimeSpan;
        _probe.Delays["slow"] = (duration, ignoresCancellation);

        // Act
        await PublishAsync(slow);
        await PublishAsync(next);
        await WaitForEffectAsync(next.MessageId);

        // Assert
        _probe.AttemptTimes(slow.MessageId).Should().HaveCount(6);
        _probe.Cancellations.Should().HaveCount(ignoresCancellation ? 0 : 6);
        (await HasEffectAsync(slow.MessageId)).Should().BeFalse();
        (await HasInboxEntryAsync(slow.MessageId)).Should().BeFalse();
        await WaitForMessagesAsync(FailedQueue, 1);
        await consumer.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenAnAttemptEndsWithinItsTimeLimit_ShouldApplyItsEffect()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var consumer = await StartConsumerAsync(TimeSpan.FromSeconds(20));
        var message = CreateMessage("slow enough");
        _probe.Delays["slow enough"] = (TimeSpan.FromSeconds(1), false);

        // Act
        await PublishAsync(message);
        await WaitForEffectAsync(message.MessageId);

        // Assert
        _probe.AttemptTimes(message.MessageId).Should().ContainSingle();
        _probe.Cancellations.Should().BeEmpty();
        (await HasInboxEntryAsync(message.MessageId)).Should().BeTrue();
        await consumer.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenTheHostStopsDuringAnAttempt_ShouldLeaveTheMessageInItsQueueWithoutCountingAFailure()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var logs = new CapturedLogs();
        using var consumer = await StartConsumerAsync(logs: logs);
        var message = CreateMessage("interrupted");
        _probe.Delays["interrupted"] = (System.Threading.Timeout.InfiniteTimeSpan, false);
        await PublishAsync(message);
        // The host stops while the handler waits, not while it still writes its effect.
        await WaitUntilAsync(
            () => Task.FromResult(_probe.Waits.Contains(message.MessageId)),
            "the handler to wait");

        // Act
        await consumer.StopAsync(cancellationToken);

        // Assert
        await WaitForMessagesAsync(Queue, 1);
        await WaitForMessagesAsync(FailedQueue, 0);
        _probe.AttemptTimes(message.MessageId).Should().ContainSingle();
        _probe.Cancellations.Should().ContainSingle();
        (await HasEffectAsync(message.MessageId)).Should().BeFalse();
        (await HasInboxEntryAsync(message.MessageId)).Should().BeFalse();
        logs.Contains($"Message {message.MessageId}", message.CorrelationId).Should().BeFalse();
    }

    [Fact]
    public async Task Consumer_WhenTheDatabaseIsDownLongerThanAllTheRetries_ShouldWaitAndProcessTheMessageOnceItIsBack()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var logs = new CapturedLogs();
        var handlerTimeout = TimeSpan.FromSeconds(3);
        // Six attempts that all pass their time limit, the waits between them and a margin.
        var outage = (handlerTimeout * 6) + (RetryBaseDelay * 31) + TimeSpan.FromSeconds(5);
        using var consumer = await StartConsumerAsync(handlerTimeout, logs);
        var message = CreateMessage("database down");

        // Act
        await database.Container.StopAsync(cancellationToken);
        try
        {
            await PublishAsync(message);
            await WaitUntilAsync(
                () => Task.FromResult(logs.EntriesWith($"{message.MessageId}").Count > 0),
                "the consumer to wait for the database");
            var atStartOfWait = logs.All();
            await Task.Delay(outage, cancellationToken);

            // Assert
            logs.All().Should().Equal(atStartOfWait, "a check writes no log line");
            await WaitForMessagesAsync(FailedQueue, 0);
            await WaitForMessagesAsync(Queue, 0);
            logs.EntriesWith($"{message.MessageId}").Should().Equal((LogLevel.Warning, true));
        }
        finally
        {
            await database.Container.StartAsync(cancellationToken);
        }

        await WaitForEffectAsync(message.MessageId);
        // Stopped first, so the acknowledgement and the last log are done.
        var next = CreateMessage("after the outage");
        await PublishAsync(next);
        await WaitForEffectAsync(next.MessageId);
        await consumer.StopAsync(cancellationToken);

        await using var context = database.CreateContext();
        var effects = await context.Effects.CountAsync(effect => effect.MessageId == message.MessageId, cancellationToken);
        effects.Should().Be(1);
        (await HasInboxEntryAsync(message.MessageId)).Should().BeTrue();
        await WaitForMessagesAsync(Queue, 0);
        await WaitForMessagesAsync(FailedQueue, 0);
        logs.All().Should().NotContain(
            entry => entry.TrimEnd().EndsWith("\nSELECT 1", StringComparison.Ordinal),
            "the check that answers writes no line either");
        // The start of the wait, its end and the result: nothing per check and no retry.
        logs.EntriesWith($"{message.MessageId}").Should().Equal(
            (LogLevel.Warning, true),
            (LogLevel.Information, false),
            (LogLevel.Information, false));
    }

    [Fact]
    public async Task Consumer_WhenTheDatabaseGoesDownDuringTheLastRetry_ShouldWaitAndKeepTheRetriesItHadUsed()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var logs = new CapturedLogs();
        var lastRetry = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var databaseStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // The sixth attempt, the one after the last retry, is held until the database is down.
        _probe.DuringAttempt = async (attempt, token) =>
        {
            if (attempt == 6)
            {
                lastRetry.SetResult();
                await databaseStopped.Task.WaitAsync(token);
            }
        };
        _probe.Failures["down on last retry"] = int.MaxValue;
        using var consumer = await StartConsumerAsync(logs: logs);
        var message = CreateMessage("down on last retry");
        await PublishAsync(message);
        await lastRetry.Task.WaitAsync(Timeout, cancellationToken);

        // Act
        await database.Container.StopAsync(cancellationToken);
        try
        {
            databaseStopped.SetResult();
            await WaitUntilAsync(
                () => Task.FromResult(logs.All().Any(entry => entry.Contains("the database cannot be reached", StringComparison.Ordinal))
                    || logs.ContainsError("Moving it to the failed-message queue", message.CorrelationId)),
                "the consumer to react to the last failure");

            // Assert
            await WaitForMessagesAsync(FailedQueue, 0);
            await WaitForMessagesAsync(Queue, 0);
            logs.ContainsError("Moving it to the failed-message queue", message.CorrelationId).Should().BeFalse();
        }
        finally
        {
            await database.Container.StartAsync(cancellationToken);
        }

        await WaitForMessagesAsync(FailedQueue, 1);
        // The six from before the outage and the one that repeats the last retry. With the retries reset, 12.
        _probe.AttemptTimes(message.MessageId).Should().HaveCount(7);
        (await HasEffectAsync(message.MessageId)).Should().BeFalse();
        await consumer.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenTheHostStopsWhileItWaitsForTheDatabase_ShouldLeaveTheMessageInItsQueue()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        using var logs = new CapturedLogs();
        using var consumer = await StartConsumerAsync(TimeSpan.FromSeconds(3), logs);
        var message = CreateMessage("stopped while waiting");
        await database.Container.StopAsync(cancellationToken);
        try
        {
            await PublishAsync(message);
            await WaitUntilAsync(
                () => Task.FromResult(logs.EntriesWith($"{message.MessageId}").Count > 0),
                "the consumer to wait for the database");

            // Act
            await consumer.StopAsync(cancellationToken);

            // Assert
            await WaitForMessagesAsync(Queue, 1);
            await WaitForMessagesAsync(FailedQueue, 0);
            logs.EntriesWith($"{message.MessageId}").Should().Equal((LogLevel.Warning, true));
        }
        finally
        {
            await database.Container.StartAsync(cancellationToken);
        }
    }

    private static OutgoingMessage<ProbeEvent> CreateMessage(string value)
    {
        return new OutgoingMessage<ProbeEvent>(
            MessageId: Guid.CreateVersion7(),
            CorrelationId: Guid.NewGuid(),
            Body: new ProbeEvent(value));
    }

    /// <summary>A message that would be readable, except for the defect.</summary>
    private static (BasicProperties Properties, string Body) CreateUnreadableMessage(
        string defect,
        Guid correlationId)
    {
        var body = """{"value":"unreadable"}""";
        var headers = new Dictionary<string, object?> { [MessagingTopology.SchemaVersionHeader] = ProbeEvent.SchemaVersion };
        var properties = new BasicProperties
        {
            MessageId = Guid.CreateVersion7().ToString(),
            Type = ProbeEvent.MessageType,
            CorrelationId = correlationId.ToString(),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers
        };

        switch (defect)
        {
            case "invalid JSON":
                body = """{"value":""";
                break;
            case "null body":
                body = "null";
                break;
            case "value of the wrong type":
                body = """{"value":["not a text"]}""";
                break;
            case "no message_id":
                properties.MessageId = null;
                break;
            case "invalid message_id":
                properties.MessageId = "not-an-id";
                break;
            case "no type":
                properties.Type = null;
                break;
            case "blank type":
                properties.Type = " ";
                break;
            case "no correlation_id":
                properties.CorrelationId = null;
                break;
            case "invalid correlation_id":
                properties.CorrelationId = "not-an-id";
                break;
            case "no headers":
                properties.Headers = null;
                break;
            case "no schema-version":
                headers.Remove(MessagingTopology.SchemaVersionHeader);
                headers["other"] = 1;
                break;
            case "null schema-version":
                headers[MessagingTopology.SchemaVersionHeader] = null;
                break;
            case "text schema-version":
                headers[MessagingTopology.SchemaVersionHeader] = "2";
                break;
            case "boolean schema-version":
                headers[MessagingTopology.SchemaVersionHeader] = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(defect), defect, "Unknown defect.");
        }

        return (properties, body);
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!await condition())
        {
            elapsed.Elapsed.Should().BeLessThan(Timeout, $"waiting for {description}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Starts a service that consumes the messages, and waits until its queue exists and is consumed.</summary>
    private async Task<IHost> StartConsumerAsync(
        TimeSpan? handlerTimeout = null,
        CapturedLogs? logs = null,
        TimeSpan? retryBaseDelay = null)
    {
        var settings = rabbitMq.CreateSettings();
        settings["Messaging:RetryBaseDelay"] = (retryBaseDelay ?? RetryBaseDelay).ToString();
        if (handlerTimeout is not null)
        {
            settings["Messaging:HandlerTimeout"] = handlerTimeout.ToString();
        }

        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(settings);
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        builder.Services.AddSingleton(_probe);
        // Retrying on failure, as a service may, restricts how transactions can be opened.
        builder.Services.AddDbContext<ConsumerDbContext>(options =>
            options.UseNpgsql(database.ConnectionString, npgsql => npgsql.EnableRetryOnFailure()));
        builder.Services.AddMessageConsumer<ConsumerDbContext, ProbeEvent, ProbeHandler>(
            builder.Configuration,
            _service);

        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        await WaitForConsumersAsync(1);

        return host;
    }

    private async Task PublishAsync<TEvent>(OutgoingMessage<TEvent> message)
        where TEvent : IIntegrationEvent
    {
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();

        // A broker that just started may not accept publishes yet.
        await WaitUntilAsync(
            async () =>
            {
                var result = await publisher.PublishAsync(message, TestContext.Current.CancellationToken);
                return result.Status == PublishStatus.Published;
            },
            "the message to be published");
    }

    /// <summary>Publishes straight to the queue, with the properties and the body as the test says.</summary>
    private async Task PublishToQueueAsync(
        BasicProperties properties,
        string body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: Queue,
            mandatory: true,
            properties,
            Encoding.UTF8.GetBytes(body),
            cancellationToken);
    }

    private async Task<bool> HasEffectAsync(Guid messageId)
    {
        await using var context = database.CreateContext();

        return await context.Effects.AnyAsync(
            effect => effect.MessageId == messageId,
            TestContext.Current.CancellationToken);
    }

    private async Task<bool> HasInboxEntryAsync(Guid messageId)
    {
        await using var context = database.CreateContext();

        return await context.Set<InboxMessage>().AnyAsync(
            inbox => inbox.MessageId == messageId && inbox.Queue == Queue,
            TestContext.Current.CancellationToken);
    }

    private async Task WaitForEffectAsync(Guid messageId)
    {
        await WaitUntilAsync(() => HasEffectAsync(messageId), $"the effect of message {messageId}");
    }

    private async Task<QueueDeclareOk?> FindQueueAsync(string queue)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        try
        {
            return await channel.QueueDeclarePassiveAsync(queue, cancellationToken);
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            // The queue does not exist yet.
            return null;
        }
    }

    private async Task WaitForConsumersAsync(uint count)
    {
        await WaitUntilAsync(
            async () => (await FindQueueAsync(Queue))?.ConsumerCount == count,
            $"{count} consumers of {Queue}");
    }

    /// <summary>Counts the messages that wait in a queue, not the ones a consumer holds.</summary>
    private async Task WaitForMessagesAsync(
        string queue,
        uint count)
    {
        await WaitUntilAsync(
            async () => (await FindQueueAsync(queue))?.MessageCount == count,
            $"{count} messages in {queue}");
    }

    /// <summary>Does what "Move messages" of the management panel does with the failed-message queue.</summary>
    private async Task MoveBackWithShovelAsync()
    {
        var shovel = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["src-protocol"] = "amqp091",
            ["src-uri"] = "amqp://",
            ["src-queue"] = FailedQueue,
            ["src-delete-after"] = "queue-length",
            ["dest-protocol"] = "amqp091",
            ["dest-uri"] = "amqp://",
            ["dest-queue"] = Queue
        });

        await ExecAsync("rabbitmq-plugins", "enable", "rabbitmq_shovel");
        await ExecAsync("rabbitmqctl", "set_parameter", "shovel", _service, shovel);
    }

    private async Task ExecAsync(params string[] command)
    {
        var result = await rabbitMq.Container.ExecAsync(command, TestContext.Current.CancellationToken);
        result.ExitCode.Should().Be(0, result.Stderr);
    }
}
