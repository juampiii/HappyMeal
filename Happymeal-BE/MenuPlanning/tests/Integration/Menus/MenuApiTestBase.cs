using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

[CollectionDefinition(Name)]
public sealed class MenuApiCollection : ICollectionFixture<MenuPlanningDatabaseFixture>
{
    public const string Name = "Menu API";
}

/// <summary>Each test gets a new service on the shared database, with its own households, so tests do not see each other.</summary>
[Collection(MenuApiCollection.Name)]
public abstract class MenuApiTestBase(MenuPlanningDatabaseFixture database) : IAsyncLifetime
{
    protected MenuPlanningDatabaseFixture Database { get; } = database;

    internal MenuApiHarness Api { get; } = new(database);

    public virtual async ValueTask InitializeAsync()
    {
        await Api.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Api.DisposeAsync();
    }
}
