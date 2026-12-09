using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Happymeal.MenuPlanning.IntegrationTests.Auth;

/// <summary>
/// Proves that the service, knowing only the address of the API, accepts the sessions of the API and nothing else,
/// whether the API is up, down or back.
/// </summary>
public class SessionValidationTests(MenuPlanningDatabaseFixture database)
    : IClassFixture<MenuPlanningDatabaseFixture>, IAsyncLifetime
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private readonly ApiNetwork _network = new();
    private readonly FakeApi _api = new();
    private MenuPlanningService _service = null!;

    public async ValueTask InitializeAsync()
    {
        await database.MigrateAsync();
        _service = new MenuPlanningService(database.ConnectionString, _network);
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static async Task<JsonObject> ReadProblemAsync(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<JsonObject>(CancellationToken))!;
    }

    [Fact]
    public async Task Health_Answers200WithoutASession_WhenTheApiIsUnreachable()
    {
        using var client = _service.CreateClient();

        var response = await client.GetAsync("/health", CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Startup_AppliesTheMigrationsToItsOwnDatabase()
    {
        await using var scope = _service.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<MenuPlanningDbContext>();

        var applied = await context.Database.GetAppliedMigrationsAsync(CancellationToken);

        applied.Should().HaveCount(2);
        applied.First().Should().EndWith("_InitialCreate");
    }

    [Fact]
    public async Task Session_Answers401WithoutAToken()
    {
        await _api.StartAsync(_network);

        var response = await _service.GetSessionProbeAsync(null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("auth.unauthenticated");
    }

    [Fact]
    public async Task Session_Answers401_ForATokenThatIsNotOne()
    {
        await _api.StartAsync(_network);

        var response = await _service.GetSessionProbeAsync("not-a-token");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_ReturnsTheHouseholdOfTheToken()
    {
        await _api.StartAsync(_network);
        var householdId = Guid.CreateVersion7();

        var response = await _service.GetSessionProbeAsync(_api.CreateToken(householdSize: 3, householdId: householdId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = (await response.Content.ReadFromJsonAsync<JsonObject>(CancellationToken))!;
        session["householdId"]!.GetValue<Guid>().Should().Be(householdId);
        session["householdSize"]!.GetValue<int>().Should().Be(3);
    }

    [Fact]
    public async Task Session_Answers401_WhenTheTokenHasNoHouseholdSize()
    {
        await _api.StartAsync(_network);

        var response = await _service.GetSessionProbeAsync(_api.CreateToken(householdSize: null));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_Answers401_ForAnExpiredToken()
    {
        await _api.StartAsync(_network);

        var response = await _service.GetSessionProbeAsync(_api.CreateToken(expiresAt: DateTime.UtcNow.AddMinutes(-5)));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_Answers401_ForAnotherAudience()
    {
        await _api.StartAsync(_network);

        var response = await _service.GetSessionProbeAsync(_api.CreateToken(audience: "someone-else"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_Answers401_ForATokenSignedWithAnotherKey()
    {
        await _api.StartAsync(_network);
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var response = await _service.GetSessionProbeAsync(_api.CreateToken(signingKey: new ECDsaSecurityKey(otherKey)));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Session_FollowsTheAvailabilityOfTheApi()
    {
        var token = _api.CreateToken();

        // The service started with the API down: no session can be checked yet, and the service stays up.
        (await _service.GetSessionProbeAsync(token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // The API is back: the first request is accepted.
        await _api.StartAsync(_network);
        (await _service.GetSessionProbeAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);

        // The keys are already read: sessions stay valid while the API is down.
        await _api.StopAsync(_network);
        (await _service.GetSessionProbeAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);
        using var client = _service.CreateClient();
        (await client.GetAsync("/health", CancellationToken)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
