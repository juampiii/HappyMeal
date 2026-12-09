using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>A PostgreSQL container with the database and the user of the service, shared by the tests of a class.</summary>
public sealed class MenuPlanningDatabaseFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("menuplanning")
        .WithUsername("menuplanning")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
    }

    /// <summary>Applies the migrations as the migration image does, with a context of its own.</summary>
    public async Task MigrateAsync()
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>().UseNpgsql(ConnectionString).Options;
        await using var context = new MenuPlanningDbContext(options);
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
