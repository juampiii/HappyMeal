using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Messaging;

/// <summary>The database of a service that consumes messages: its inbox, its outbox and what its handler writes.</summary>
public sealed class ConsumerDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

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
            .UseNpgsql(ConnectionString)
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
