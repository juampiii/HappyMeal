using System.Diagnostics;
using System.Text;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Correlation;
using Happymeal.Messaging.Outbox;
using Happymeal.Messaging.RabbitMq;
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

    private async Task<IHost> StartDispatcherAsync(int batchSize = 20)
    {
        var settings = fixture.RabbitMq.CreateSettings();
        settings["Outbox:PollInterval"] = TimeSpan.FromSeconds(1).ToString();
        settings["Outbox:BatchSize"] = batchSize.ToString();

        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDbContext<PlannerDbContext>(options => options.UseNpgsql(fixture.ConnectionString));
        builder.Services.AddOutboxDispatcher<PlannerDbContext>(builder.Configuration);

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
