using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.Outbox;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Messaging;

/// <summary>The database of a service that consumes messages: its inbox, its outbox and what its handler writes.</summary>
public sealed class ConsumerDatabaseFixture : IAsyncLifetime
{
    // Fixed, because a random port changes when the container is stopped and started again.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithPortBinding(FreePort.Get(), PostgreSqlBuilder.PostgreSqlPort)
        .Build();

    public PostgreSqlContainer Container => _container;

    /// <summary>Read once at the start: a stopped container has no mapped port to build it from.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public ConsumerDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ConsumerDbContext>()
            // Without a pool, so a test never reads with a connection that a restart of the database broke.
            .UseNpgsql($"{ConnectionString};Pooling=false")
            .Options;

        return new ConsumerDbContext(options);
    }
}

public sealed class ConsumerDbContext(DbContextOptions<ConsumerDbContext> options) : DbContext(options)
{
    public DbSet<Effect> Effects => Set<Effect>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddInbox();
        modelBuilder.AddOutbox();
    }
}

public sealed class Effect
{
    public int Id { get; set; }

    public Guid MessageId { get; set; }

    public required string Value { get; set; }
}
