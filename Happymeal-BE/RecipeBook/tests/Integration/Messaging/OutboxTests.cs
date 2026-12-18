using System.Diagnostics;
using System.Text;
using Happymeal.Messaging;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Correlation;
using Happymeal.Messaging.Outbox;
using Happymeal.Messaging.RabbitMq;
using Happymeal.Observability;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Messaging;

/// <summary>The outbox of a service that is not the recipe book, with a schema of its own.</summary>
public sealed class OutboxTests(OutboxFixture fixture) : IClassFixture<OutboxFixture>, IAsyncLifetime
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var context = fixture.CreateContext();
        await context.Set<OutboxMessage>().ExecuteDeleteAsync(CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Dispatcher_WhenAnEventIsSaved_ShouldPublishItAsStoredWithTheRowIdAsMessageId()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        var correlationId = scope.ServiceProvider.GetRequiredService<ICorrelationContext>().CorrelationId;
        var messageId = GetOutbox(scope).Add(new ProbeEvent("a"), DateTimeOffset.UtcNow);
        var rowsBeforeSaving = await CountRowsAsync();
        await context.SaveChangesAsync(CancellationToken);

        // Act
        using var dispatcher = await StartDispatcherAsync();
        var rows = await WaitForProcessedAsync(count: 1);
        var delivered = await ReadQueueAsync(queue);
        await dispatcher.StopAsync(CancellationToken);

        // Assert
        rowsBeforeSaving.Should().Be(0);
        var row = rows.Single();
        row.Id.Should().Be(messageId);
        row.Attempts.Should().Be(0);
        row.DeadLetteredOn.Should().BeNull();

        var message = delivered.Should().ContainSingle().Subject;
        message.RoutingKey.Should().Be("tests.probe");
        message.BasicProperties.MessageId.Should().Be(messageId.ToString());
        message.BasicProperties.Type.Should().Be("tests.probe");
        message.BasicProperties.CorrelationId.Should().Be(correlationId.ToString());
        message.BasicProperties.Headers![MessagingTopology.SchemaVersionHeader].Should().Be(2);
        Encoding.UTF8.GetString(message.Body.Span).Should().Be("""{"value":"a"}""");
    }

    [Fact]
    public async Task Dispatcher_WhenTwoInstancesRun_ShouldPublishEachMessageOnce()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        var outbox = GetOutbox(scope);
        var ids = Enumerable.Range(0, 100)
            .Select(i => outbox.Add(new ProbeEvent($"{i}"), DateTimeOffset.UtcNow))
            .ToList();
        await context.SaveChangesAsync(CancellationToken);

        // Act
        using var first = await StartDispatcherAsync(batchSize: 10);
        using var second = await StartDispatcherAsync(batchSize: 10);
        await WaitForProcessedAsync(count: 100);
        await first.StopAsync(CancellationToken);
        await second.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        delivered.Select(message => Guid.Parse(message.BasicProperties.MessageId!)).Should().BeEquivalentTo(ids);
    }

    [Fact]
    public async Task Dispatcher_WhenSomeMessagesWereAlreadyClaimed_ShouldPublishTheNewOnesFirst()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        var outbox = GetOutbox(scope);
        var longAgo = DateTimeOffset.UtcNow.AddHours(-1);
        var waitingId = outbox.Add(new ProbeEvent("waiting"), longAgo);
        await context.SaveChangesAsync(CancellationToken);
        await context.Set<OutboxMessage>().ExecuteUpdateAsync(
            rows => rows.SetProperty(row => row.ClaimedAt, longAgo),
            CancellationToken);
        var newId = outbox.Add(new ProbeEvent("new"), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);

        // Act
        using var dispatcher = await StartDispatcherAsync(batchSize: 1);
        await WaitForProcessedAsync(count: 2);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        delivered.Select(message => message.BasicProperties.MessageId)
            .Should().Equal(newId.ToString(), waitingId.ToString());
    }

    [Fact]
    public async Task Dispatcher_WhenARowHasNoSchemaVersion_ShouldSetItAsideWithoutPublishingIt()
    {
        // Arrange: what code from before the outbox held integration events would insert.
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        GetOutbox(scope).Add(new ProbeEvent("old"), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);
        await context.Set<OutboxMessage>().ExecuteUpdateAsync(
            rows => rows.SetProperty(row => row.SchemaVersion, 0),
            CancellationToken);

        // Act
        using var dispatcher = await StartDispatcherAsync();
        var rows = await WaitForProcessedAsync(count: 1);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        var row = rows.Single();
        row.DeadLetteredOn.Should().NotBeNull();
        row.Error.Should().Be("The row is not an integration event.");
        delivered.Should().BeEmpty();
    }

    [Fact]
    public async Task Add_WhenThereIsASampledActivity_ShouldStoreItsW3CContext()
    {
        // Arrange
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        using var activity = StartActivity(ActivityTraceFlags.Recorded);

        // Act
        GetOutbox(scope).Add(new ProbeEvent("a"), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);

        // Assert
        var row = await GetSingleRowAsync();
        // The runtime may add its own flag bits (random trace id) next to the sampled one, so the id of the activity is the reference.
        row.TraceParent.Should().Be(activity.Id);
        row.TraceParent!.Length.Should().Be(OutboxMessage.MaxTraceParentLength);
        ActivityContext.TryParse(row.TraceParent, null, isRemote: true, out var stored).Should().BeTrue();
        stored.TraceFlags.HasFlag(ActivityTraceFlags.Recorded).Should().BeTrue();
    }

    [Fact]
    public async Task Add_WhenTheActivityIsNotSampled_ShouldStoreItsContextWithTheFlagOff()
    {
        // Arrange
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        using var activity = StartActivity(ActivityTraceFlags.None);

        // Act
        GetOutbox(scope).Add(new ProbeEvent("a"), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);

        // Assert
        var row = await GetSingleRowAsync();
        row.TraceParent.Should().Be(activity.Id);
        ActivityContext.TryParse(row.TraceParent, null, isRemote: true, out var stored).Should().BeTrue();
        stored.TraceFlags.HasFlag(ActivityTraceFlags.Recorded).Should().BeFalse();
    }

    [Fact]
    public async Task Add_WhenThereIsNoCurrentActivity_ShouldStoreNoContext()
    {
        // Arrange
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        Activity.Current = null;

        // Act
        GetOutbox(scope).Add(new ProbeEvent("a"), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);

        // Assert
        var row = await GetSingleRowAsync();
        row.TraceParent.Should().BeNull();
    }

    [Fact]
    public async Task Dispatcher_WhenTheRowHasASampledContext_ShouldPublishInAChildSpanAndSendItsContextAsTraceparent()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        var traceId = ActivityTraceId.CreateRandom();
        var parentSpanId = ActivitySpanId.CreateRandom();
        await AddProbeAsync("a", $"00-{traceId}-{parentSpanId}-01");
        var telemetry = new TelemetryCapture();

        // Act
        using var dispatcher = await StartDispatcherAsync(telemetry: telemetry);
        await WaitForProcessedAsync(count: 1);
        var spans = await telemetry.WaitForSpansAsync(
            exported => exported.Any(span => span.TraceId == traceId),
            CancellationToken);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        var publishing = spans.Should().ContainSingle(span => span.TraceId == traceId).Subject;
        publishing.Source.Name.Should().Be(MessagingTelemetry.SourceName);
        publishing.Kind.Should().Be(ActivityKind.Producer);
        publishing.ParentSpanId.Should().Be(parentSpanId);
        publishing.GetTagItem("messaging.rabbitmq.destination.routing_key").Should().Be("tests.probe");
        publishing.Status.Should().Be(ActivityStatusCode.Unset);

        var message = delivered.Should().ContainSingle().Subject;
        GetTraceParent(message).Should().Be($"00-{traceId}-{publishing.SpanId}-01");
        message.BasicProperties.CorrelationId.Should().NotBeNullOrEmpty();
        message.BasicProperties.Headers![MessagingTopology.SchemaVersionHeader].Should().Be(2);
    }

    [Fact]
    public async Task Dispatcher_WhenTheRowHasAnUnsampledContext_ShouldKeepTheTraceAndTheFlagOff()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        var traceId = ActivityTraceId.CreateRandom();
        await AddProbeAsync("a", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-00");
        var telemetry = new TelemetryCapture();

        // Act
        using var dispatcher = await StartDispatcherAsync(telemetry: telemetry);
        await WaitForProcessedAsync(count: 1);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        GetTraceParent(delivered.Should().ContainSingle().Subject)
            .Should().MatchRegex($"^00-{traceId}-[0-9a-f]{{16}}-00$");
        telemetry.Spans.Spans.Should().NotContain(span => span.TraceId == traceId, "the decision not to sample is respected");
    }

    [Fact]
    public async Task Dispatcher_WhenNobodyListensToTheSpans_ShouldKeepTheTraceOfTheRow()
    {
        // Arrange: without the shared setup the span may not exist, and then the stored context goes on as it is.
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        var traceId = ActivityTraceId.CreateRandom();
        await AddProbeAsync("a", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        // Act
        using var dispatcher = await StartDispatcherAsync();
        await WaitForProcessedAsync(count: 1);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        GetTraceParent(delivered.Should().ContainSingle().Subject)
            .Should().MatchRegex($"^00-{traceId}-[0-9a-f]{{16}}-01$");
    }

    [Fact]
    public async Task Dispatcher_WhenTheRowHasNoContext_ShouldPublishWithoutTraceparentAndWithoutError()
    {
        // Arrange: a row that existed before the column, or one added without an activity.
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await AddProbeAsync("old", traceParent: null);
        var telemetry = new TelemetryCapture();

        // Act
        using var dispatcher = await StartDispatcherAsync(telemetry: telemetry);
        var rows = await WaitForProcessedAsync(count: 1);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        var row = rows.Single();
        row.Error.Should().BeNull();
        row.DeadLetteredOn.Should().BeNull();
        var message = delivered.Should().ContainSingle().Subject;
        message.BasicProperties.Headers.Should().NotContainKey(MessagingTopology.TraceParentHeader);
        message.BasicProperties.Headers.Should().ContainKey(MessagingTopology.SchemaVersionHeader);
        telemetry.Spans.Spans.Should().NotContain(
            span => span.Source.Name == MessagingTelemetry.SourceName && span.GetTagItem("messaging.message.id") as string == row.Id.ToString());
    }

    [Fact]
    public async Task Dispatcher_WhenTheStoredContextCannotBeRead_ShouldPublishWithoutTraceparentAndWithoutError()
    {
        // Arrange
        var queue = await fixture.RabbitMq.DeclareQueueAsync(ProbeEvent.MessageType);
        await AddProbeAsync("odd", traceParent: "not-a-traceparent");

        // Act
        using var dispatcher = await StartDispatcherAsync();
        var rows = await WaitForProcessedAsync(count: 1);
        await dispatcher.StopAsync(CancellationToken);
        var delivered = await ReadQueueAsync(queue);

        // Assert
        rows.Single().Error.Should().BeNull();
        delivered.Should().ContainSingle().Subject.BasicProperties.Headers.Should()
            .NotContainKey(MessagingTopology.TraceParentHeader);
    }

    [Fact]
    public async Task Dispatcher_WhenThePublicationFails_ShouldMarkItsSpanAsAnError()
    {
        // Arrange: no broker at the address, so the publication is a temporary failure.
        var traceId = ActivityTraceId.CreateRandom();
        await AddProbeAsync("a", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        var telemetry = new TelemetryCapture();

        // Act
        using var dispatcher = await StartDispatcherAsync(telemetry: telemetry, withoutBroker: true);
        var spans = await telemetry.WaitForSpansAsync(
            exported => exported.Any(span => span.TraceId == traceId),
            CancellationToken);
        await dispatcher.StopAsync(CancellationToken);

        // Assert
        var publishing = spans.First(span => span.TraceId == traceId);
        publishing.Status.Should().Be(ActivityStatusCode.Error);
        publishing.StatusDescription.Should().Be("Messaging is not configured.");
    }

    private static Activity StartActivity(ActivityTraceFlags flags)
    {
        var activity = new Activity("request") { ActivityTraceFlags = flags };

        return activity.Start();
    }

    private static string? GetTraceParent(BasicGetResult message)
    {
        return message.BasicProperties.Headers!.TryGetValue(MessagingTopology.TraceParentHeader, out var value)
            ? Encoding.UTF8.GetString((byte[])value!)
            : null;
    }

    private async Task AddProbeAsync(
        string value,
        string? traceParent)
    {
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlannerDbContext>();
        var id = GetOutbox(scope).Add(new ProbeEvent(value), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync(CancellationToken);
        await context.Set<OutboxMessage>().Where(row => row.Id == id).ExecuteUpdateAsync(
            rows => rows.SetProperty(row => row.TraceParent, traceParent),
            CancellationToken);
    }

    private async Task<OutboxMessage> GetSingleRowAsync()
    {
        await using var context = fixture.CreateContext();

        return await context.Set<OutboxMessage>().AsNoTracking().SingleAsync(CancellationToken);
    }

    private static IOutbox<PlannerDbContext> GetOutbox(AsyncServiceScope scope)
    {
        return scope.ServiceProvider.GetRequiredService<IOutbox<PlannerDbContext>>();
    }

    /// <summary>The services of a publishing service without a host, so its dispatcher does not run.</summary>
    private ServiceProvider CreateServices()
    {
        return new ServiceCollection()
            .AddDbContext<PlannerDbContext>(options => options.UseNpgsql(fixture.ConnectionString))
            .AddOutboxDispatcher<PlannerDbContext>(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
    }

    private async Task<IHost> StartDispatcherAsync(
        int batchSize = 20,
        TelemetryCapture? telemetry = null,
        bool withoutBroker = false)
    {
        Dictionary<string, string?> settings = withoutBroker ? new() : fixture.RabbitMq.CreateSettings();
        settings["Outbox:PollInterval"] = TimeSpan.FromSeconds(1).ToString();
        settings["Outbox:BatchSize"] = batchSize.ToString();

        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDbContext<PlannerDbContext>(options => options.UseNpgsql(fixture.ConnectionString));
        builder.Services.AddOutboxDispatcher<PlannerDbContext>(builder.Configuration);
        if (telemetry is not null)
        {
            builder.AddHappymealObservability();
            telemetry.AttachTo(builder.Services);
        }

        var host = builder.Build();
        await host.StartAsync(CancellationToken);

        return host;
    }

    private async Task<int> CountRowsAsync()
    {
        await using var context = fixture.CreateContext();

        return await context.Set<OutboxMessage>().CountAsync(CancellationToken);
    }

    private async Task<List<OutboxMessage>> WaitForProcessedAsync(int count)
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            await using var context = fixture.CreateContext();
            var rows = await context.Set<OutboxMessage>().AsNoTracking().ToListAsync(CancellationToken);
            if (rows.Count(row => row.ProcessedOn is not null) == count)
            {
                return rows;
            }

            elapsed.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(1), "the outbox should be dispatched");
            await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        }
    }

    private async Task<List<BasicGetResult>> ReadQueueAsync(string queue)
    {
        await using var connection = await fixture.RabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);

        List<BasicGetResult> messages = [];
        while (await channel.BasicGetAsync(queue, autoAck: true, CancellationToken) is { } message)
        {
            messages.Add(message);
        }

        return messages;
    }
}

public sealed class OutboxFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public RabbitMqFixture RabbitMq { get; } = new();

    public string ConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await RabbitMq.InitializeAsync();

        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await RabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public PlannerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<PlannerDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        return new PlannerDbContext(options);
    }
}

public sealed class PlannerDbContext(DbContextOptions<PlannerDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("planner");
        modelBuilder.AddOutbox();
    }
}
