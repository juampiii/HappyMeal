using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Happymeal.Messaging;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Publishing;
using Happymeal.Messaging.RabbitMq;
using Happymeal.Observability;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace Happymeal.IntegrationTests.Messaging;

/// <summary>
/// The spans of the consumer, read from the in-memory exporters. The spans of the whole process reach the capture, so
/// each test uses a trace id of its own, or the id of its message.
/// </summary>
public sealed class ConsumerTracingTests(
    RabbitMqFixture rabbitMq,
    ConsumerDatabaseFixture database) : IClassFixture<RabbitMqFixture>, IClassFixture<ConsumerDatabaseFixture>
{
    private static readonly TimeSpan RetryBaseDelay = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private readonly string _service = $"tests-{Guid.NewGuid():N}";
    private readonly Probe _probe = new();
    private readonly TelemetryCapture _telemetry = new();

    private string Queue => $"{_service}.tests-probe";

    private string FailedQueue => $"{Queue}.failed";

    [Fact]
    public async Task Consumer_WhenTheMessageCarriesATraceparent_ShouldHandleItInAChildSpanOfThePublishingSpan()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("traced", traceParent);

        // Act
        await PublishAsync(message);
        var spans = await WaitForHandlingAsync(message.MessageId);

        // Assert
        var trace = SpansOf(spans, traceId);
        var handling = trace.Should().ContainSingle(span => span.Kind == ActivityKind.Consumer).Subject;
        handling.Source.Name.Should().Be(MessagingTelemetry.SourceName);
        handling.TraceId.Should().Be(traceId);
        handling.ParentSpanId.Should().Be(publishingSpanId);
        handling.GetTagItem("messaging.message.id").Should().Be(message.MessageId.ToString());
        handling.GetTagItem("messaging.destination.name").Should().Be(Queue);
        handling.Status.Should().Be(ActivityStatusCode.Unset);

        var attempt = trace.Should().ContainSingle(span => span.Source.Name == MessagingTelemetry.SourceName
            && span.Kind == ActivityKind.Internal).Subject;
        attempt.ParentSpanId.Should().Be(handling.SpanId);
        attempt.GetTagItem("happymeal.messaging.attempt").Should().Be(1);

        // What the handler does in the database belongs to the same trace.
        var databaseSpans = trace.Where(span => span.Kind == ActivityKind.Client
            && (span.GetTagItem("db.system.name") ?? span.GetTagItem("db.system")) as string == "postgresql").ToList();
        databaseSpans.Should().NotBeEmpty("the handler writes to the database");
        databaseSpans.Should().AllSatisfy(span => IsDescendantOf(span, handling, trace).Should().BeTrue());

        // The logs written while handling carry the trace.
        _telemetry.Logs.Records.Should().Contain(record => record.TraceId == traceId
            && record.Message!.Contains($"Message {message.MessageId}"));
    }

    [Fact]
    public async Task Consumer_WhenTheMessageIsHandledLongAfterItWasPublished_ShouldStayInTheTraceOfItsPublication()
    {
        // Arrange
        using (var firstRun = await StartConsumerAsync())
        {
            await firstRun.StopAsync(CancellationToken);
        }

        await WaitForConsumersAsync(0);
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("late", traceParent);
        var publishedAt = DateTime.UtcNow;
        await PublishAsync(message);
        var wait = TimeSpan.FromSeconds(1);
        await Task.Delay(wait, CancellationToken);

        // Act
        using var secondRun = await StartConsumerAsync();
        var spans = await WaitForHandlingAsync(message.MessageId);

        // Assert
        var handling = SpansOf(spans, traceId).Should().ContainSingle(span => span.Kind == ActivityKind.Consumer).Subject;
        handling.ParentSpanId.Should().Be(publishingSpanId);
        handling.StartTimeUtc.Should().BeAfter(publishedAt + wait - TimeSpan.FromMilliseconds(100));
        await secondRun.StopAsync(CancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenTheFirstAttemptFailsAndTheSecondWorks_ShouldKeepBothAttemptsInTheSameTrace()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("retried", traceParent);
        _probe.Failures["retried"] = 1;

        // Act
        await PublishAsync(message);
        var spans = await WaitForHandlingAsync(message.MessageId);

        // Assert
        var trace = SpansOf(spans, traceId);
        var handling = trace.Should().ContainSingle(span => span.Kind == ActivityKind.Consumer).Subject;
        handling.ParentSpanId.Should().Be(publishingSpanId);
        handling.Status.Should().Be(ActivityStatusCode.Unset, "the message was handled in the end");
        var attempts = trace.Where(span => span.Kind == ActivityKind.Internal
            && span.Source.Name == MessagingTelemetry.SourceName).OrderBy(span => span.StartTimeUtc).ToList();
        attempts.Should().HaveCount(2);
        attempts.Should().AllSatisfy(span => span.ParentSpanId.Should().Be(handling.SpanId));
        // The database is checked between the attempts, outside the trace of the message.
        trace.Where(span => span.Kind == ActivityKind.Client
                && (span.GetTagItem("db.system.name") ?? span.GetTagItem("db.system")) as string == "postgresql")
            .Should().AllSatisfy(span => attempts.Should().Contain(attempt => IsDescendantOf(span, attempt, trace)));
        attempts.Select(span => span.GetTagItem("happymeal.messaging.attempt")).Should().Equal(1, 2);
        var failed = attempts[0];
        failed.Status.Should().Be(ActivityStatusCode.Error);
        failed.StatusDescription.Should().Be("Failing on purpose for retried.");
        failed.GetTagItem("error.type").Should().Be(typeof(InvalidOperationException).FullName);
        var exceptionEvent = failed.Events.Should().ContainSingle(item => item.Name == "exception").Subject;
        exceptionEvent.Tags.Should().Contain(tag => tag.Key == "exception.type"
            && (string?)tag.Value == typeof(InvalidOperationException).FullName);
        exceptionEvent.Tags.Should().NotContain(tag => tag.Key == "exception.stacktrace");
        attempts[1].Status.Should().Be(ActivityStatusCode.Unset);
    }

    [Fact]
    public async Task Consumer_WhenTheHandlerAlwaysFails_ShouldMarkTheSpansAsErrorsAndKeepTheContextOfTheFailedMessage()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("failing", traceParent);
        // Six attempts fail, and then the message is set aside.
        _probe.Failures["failing"] = 6;

        // Act
        await PublishAsync(message);
        await WaitForMessagesAsync(FailedQueue, 1);
        var spans = await WaitForHandlingAsync(message.MessageId);

        // Assert
        var trace = SpansOf(spans, traceId);
        var handling = trace.Should().ContainSingle(span => span.Kind == ActivityKind.Consumer).Subject;
        handling.ParentSpanId.Should().Be(publishingSpanId);
        handling.Status.Should().Be(ActivityStatusCode.Error);
        handling.StatusDescription.Should().Be("Failing on purpose for failing.");
        handling.GetTagItem("error.type").Should().Be(typeof(InvalidOperationException).FullName);
        var attempts = trace.Where(span => span.Kind == ActivityKind.Internal
            && span.Source.Name == MessagingTelemetry.SourceName).ToList();
        attempts.Should().HaveCount(6);
        attempts.Should().AllSatisfy(span => span.Status.Should().Be(ActivityStatusCode.Error));

        // Moved back to its queue, the message would be handled in the same trace.
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
        var failed = await channel.BasicGetAsync(FailedQueue, autoAck: true, CancellationToken);
        failed.Should().NotBeNull();
        Encoding.UTF8.GetString((byte[])failed!.BasicProperties.Headers![MessagingTopology.TraceParentHeader]!)
            .Should().Be(traceParent);
    }

    [Fact]
    public async Task Consumer_WhenTheMessageCannotBeRead_ShouldMarkTheHandlingSpanAsAnErrorWithoutAttemptSpans()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("unreadable", traceParent: null);

        // Act
        await PublishRawAsync(message, includeHeader: true, traceParent, body: "not JSON");
        var spans = await WaitForHandlingAsync(message.MessageId);

        // Assert
        var handling = SpansOf(spans, traceId).Should()
            .ContainSingle(span => span.Source.Name == MessagingTelemetry.SourceName).Subject;
        handling.Kind.Should().Be(ActivityKind.Consumer);
        handling.ParentSpanId.Should().Be(publishingSpanId);
        handling.Status.Should().Be(ActivityStatusCode.Error);
        handling.GetTagItem("error.type").Should().Be(typeof(JsonException).FullName);
        _probe.Attempts.Should().BeEmpty();
        await WaitForMessagesAsync(FailedQueue, 1);
    }

    [Fact]
    public async Task Consumer_WhenAMessageIsDeliveredAgain_ShouldHandleItInAnotherSpanOfTheSameTrace()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var (traceId, publishingSpanId, traceParent) = NewPublishingContext();
        var message = CreateMessage("twice", traceParent);

        // Act
        await PublishAsync(message);
        await PublishAsync(message);
        var spans = await _telemetry.WaitForSpansAsync(
            exported => SpansOf(exported, traceId).Count(span => span.Kind == ActivityKind.Consumer) == 2,
            CancellationToken);

        // Assert
        var handlings = SpansOf(spans, traceId).Where(span => span.Kind == ActivityKind.Consumer).ToList();
        handlings.Should().HaveCount(2);
        handlings.Should().AllSatisfy(span => span.ParentSpanId.Should().Be(publishingSpanId));
        _probe.AttemptTimes(message.MessageId).Should().ContainSingle("the inbox applies the effect once");
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "not-a-traceparent")]
    [InlineData(true, "00-00000000000000000000000000000000-0000000000000000-01")]
    [InlineData(true, "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7")]
    public async Task Consumer_WhenTheTraceparentIsMissingOrCannotBeRead_ShouldHandleTheMessageWithoutATraceAndWithoutAnError(
        bool includeHeader,
        string? traceParent)
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var message = CreateMessage("untraced", traceParent: null);
        var marker = CreateMessage("marker", NewPublishingContext().TraceParent);

        // Act
        await PublishRawAsync(message, includeHeader, traceParent);
        await PublishAsync(marker);
        // The messages are handled one at a time, so the one before the marker is finished when the marker is.
        var spans = await WaitForHandlingAsync(marker.MessageId);

        // Assert
        (await HasEffectAsync(message.MessageId)).Should().BeTrue();
        _probe.AttemptTimes(message.MessageId).Should().ContainSingle();
        spans.Should().NotContain(span => span.Source.Name == MessagingTelemetry.SourceName
            && span.GetTagItem("messaging.message.id") as string == message.MessageId.ToString());
        spans.Where(span => span.Source.Name == MessagingTelemetry.SourceName
            && span.Kind == ActivityKind.Internal && span.ParentSpanId == default)
            .Should().BeEmpty("an attempt never starts a trace of its own");
        spans.Should().NotContain(
            span => span.Source.Name == "Npgsql" && span.ParentSpanId == default,
            "the database spans of a message without a trace are dropped, not exported as traces of their own");
        await WaitForMessagesAsync(FailedQueue, 0);
    }

    [Fact]
    public async Task Consumer_WhenTheTraceparentSaysNotSampled_ShouldHandleTheMessageAndRecordNoSpans()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var traceId = ActivityTraceId.CreateRandom();
        var message = CreateMessage("unsampled", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-00");
        var marker = CreateMessage("marker", NewPublishingContext().TraceParent);

        // Act
        await PublishAsync(message);
        await PublishAsync(marker);
        var spans = await WaitForHandlingAsync(marker.MessageId);

        // Assert
        (await HasEffectAsync(message.MessageId)).Should().BeTrue();
        spans.Should().NotContain(span => span.TraceId == traceId, "the decision not to sample is respected");
    }

    private static (ActivityTraceId TraceId, ActivitySpanId SpanId, string TraceParent) NewPublishingContext()
    {
        var traceId = ActivityTraceId.CreateRandom();
        var spanId = ActivitySpanId.CreateRandom();

        return (traceId, spanId, $"00-{traceId}-{spanId}-01");
    }

    private static IReadOnlyList<Activity> SpansOf(
        IReadOnlyList<Activity> spans,
        ActivityTraceId traceId)
    {
        return [.. spans.Where(span => span.TraceId == traceId)];
    }

    private static bool IsDescendantOf(
        Activity span,
        Activity ancestor,
        IReadOnlyList<Activity> trace)
    {
        for (var parent = span.ParentSpanId; parent != default;)
        {
            if (parent == ancestor.SpanId)
            {
                return true;
            }

            parent = trace.FirstOrDefault(candidate => candidate.SpanId == parent)?.ParentSpanId ?? default;
        }

        return false;
    }

    private static OutgoingMessage<ProbeEvent> CreateMessage(
        string value,
        string? traceParent)
    {
        return new OutgoingMessage<ProbeEvent>(
            MessageId: Guid.CreateVersion7(),
            CorrelationId: Guid.NewGuid(),
            Body: new ProbeEvent(value),
            TraceParent: traceParent);
    }

    /// <summary>Waits until the handling span of the message is exported, which happens after its acknowledgement.</summary>
    private async Task<IReadOnlyList<Activity>> WaitForHandlingAsync(Guid messageId)
    {
        var spans = await _telemetry.WaitForSpansAsync(
            exported => exported.Any(span => span.Kind == ActivityKind.Consumer
                && span.GetTagItem("messaging.message.id") as string == messageId.ToString()),
            CancellationToken);
        spans.Should().Contain(
            span => span.Kind == ActivityKind.Consumer && span.GetTagItem("messaging.message.id") as string == messageId.ToString(),
            $"the handling of message {messageId} must have been exported");

        return spans;
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!await condition())
        {
            elapsed.Elapsed.Should().BeLessThan(Timeout, $"waiting for {description}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        }
    }

    /// <summary>Starts a service that consumes the messages with the shared observability setup.</summary>
    private async Task<IHost> StartConsumerAsync()
    {
        var settings = rabbitMq.CreateSettings();
        settings["Messaging:RetryBaseDelay"] = RetryBaseDelay.ToString();

        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddHappymealObservability();
        _telemetry.AttachTo(builder.Services);
        builder.Services.AddSingleton(_probe);
        // Retrying on failure, as a service may, restricts how transactions can be opened.
        builder.Services.AddDbContext<ConsumerDbContext>(options =>
            options.UseNpgsql(database.ConnectionString, npgsql => npgsql.EnableRetryOnFailure()));
        builder.Services.AddMessageConsumer<ConsumerDbContext, ProbeEvent, ProbeHandler>(
            builder.Configuration,
            _service);

        var host = builder.Build();
        await host.StartAsync(CancellationToken);
        await WaitForConsumersAsync(1);

        return host;
    }

    private async Task PublishAsync(OutgoingMessage<ProbeEvent> message)
    {
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();

        await WaitUntilAsync(
            async () => (await publisher.PublishAsync(message, CancellationToken)).Status == PublishStatus.Published,
            "the message to be published");
    }

    /// <summary>
    /// Publishes as the library does, but with the header the test says: none, or one whose value is
    /// <paramref name="traceParent"/>, which may be null.
    /// </summary>
    private async Task PublishRawAsync(
        OutgoingMessage<ProbeEvent> message,
        bool includeHeader,
        string? traceParent,
        string? body = null)
    {
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
        var headers = new Dictionary<string, object?> { [MessagingTopology.SchemaVersionHeader] = ProbeEvent.SchemaVersion };
        if (includeHeader)
        {
            headers[MessagingTopology.TraceParentHeader] = traceParent;
        }

        await channel.BasicPublishAsync(
            MessagingTopology.Exchange,
            ProbeEvent.MessageType,
            mandatory: false,
            new BasicProperties
            {
                MessageId = message.MessageId.ToString(),
                Type = ProbeEvent.MessageType,
                CorrelationId = message.CorrelationId.ToString(),
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Headers = headers
            },
            Encoding.UTF8.GetBytes(body ?? $$"""{"value":"{{message.Body.Value}}"}"""),
            CancellationToken);
    }

    private async Task<bool> HasEffectAsync(Guid messageId)
    {
        await using var context = database.CreateContext();

        return await context.Effects.AnyAsync(effect => effect.MessageId == messageId, CancellationToken);
    }

    private async Task<QueueDeclareOk?> FindQueueAsync(string queue)
    {
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
        try
        {
            return await channel.QueueDeclarePassiveAsync(queue, CancellationToken);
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

    private async Task WaitForMessagesAsync(
        string queue,
        uint count)
    {
        await WaitUntilAsync(
            async () => (await FindQueueAsync(queue))?.MessageCount == count,
            $"{count} messages in {queue}");
    }
}
