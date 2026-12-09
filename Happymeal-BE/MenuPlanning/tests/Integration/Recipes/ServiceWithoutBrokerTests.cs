using System.Net;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

namespace Happymeal.MenuPlanning.IntegrationTests.Recipes;

/// <summary>RabbitMQ is optional: without it the service starts and answers, and the messages wait.</summary>
public class ServiceWithoutBrokerTests(MenuPlanningDatabaseFixture database)
    : IClassFixture<MenuPlanningDatabaseFixture>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await database.MigrateAsync();
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Health_Answers200_WhenNoBrokerIsConfigured()
    {
        await using var service = new MenuPlanningService(database.ConnectionString, new ApiNetwork());
        using var client = service.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Health_Answers200_WhenTheBrokerIsConfiguredButUnreachable()
    {
        var messaging = new Dictionary<string, string?>
        {
            ["Messaging:Host"] = "127.0.0.1",
            // Nothing listens on port 1.
            ["Messaging:Port"] = "1",
            ["Messaging:Username"] = "happymeal",
            ["Messaging:Password"] = "none"
        };
        await using var service = new MenuPlanningService(database.ConnectionString, new ApiNetwork(), messaging);
        using var client = service.CreateClient();

        var response = await client.GetAsync("/health", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
