using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net.Http.Headers;
using System.Security.Claims;

namespace Happymeal.IntegrationTests.Auth;

/// <summary>What a service learns from an accepted session.</summary>
internal sealed record CheckedSession(
    Guid MemberId,
    string Email,
    Guid HouseholdId);

/// <summary>
/// A minimal service that checks HappyMeal sessions, and the example for the services to come, such as the menu
/// planner. It holds no key and no HappyMeal code: its only setting is the address of the API. The standard .NET
/// bearer validation reads the discovery document and the public key from there and caches them.
/// </summary>
internal sealed class SessionCheckerService : IAsyncDisposable
{
    /// <summary>The audience of every HappyMeal access token, a fixed value of the contract.</summary>
    private const string Audience = "happymeal";

    private const string SessionRoute = "/session";

    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private SessionCheckerService(WebApplication app)
    {
        _app = app;
        _client = app.GetTestClient();
    }

    /// <param name="apiAddress">The only setting a deployed service needs.</param>
    /// <param name="network">Test plumbing: carries the requests to the in-memory API.</param>
    /// <param name="refreshInterval">
    /// The shortest time between two reads of the keys caused by an unknown <c>kid</c>. Null keeps the .NET default.
    /// </param>
    public static async Task<SessionCheckerService> StartAsync(
        Uri apiAddress,
        HttpMessageHandler network,
        TimeSpan? refreshInterval = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthorization();
        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                // The issuer and the keys come from <address>/.well-known/openid-configuration.
                options.Authority = apiAddress.ToString();
                // Services reach the API inside the server, over plain HTTP.
                options.RequireHttpsMetadata = false;
                options.Audience = Audience;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.ValidAlgorithms = ["ES256"];
                // The same tolerance as the API. The .NET default is five minutes.
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
                options.BackchannelHttpHandler = network;
                if (refreshInterval is { } interval)
                {
                    options.RefreshInterval = interval;
                }
            });

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet(SessionRoute, (ClaimsPrincipal user) => Results.Ok(new CheckedSession(
                Guid.Parse(user.FindFirstValue("sub")!),
                user.FindFirstValue("email")!,
                Guid.Parse(user.FindFirstValue("household_id")!))))
            .RequireAuthorization();
        await app.StartAsync(TestContext.Current.CancellationToken);

        return new SessionCheckerService(app);
    }

    /// <summary>Calls the service as a member would, with <paramref name="accessToken"/> as bearer token.</summary>
    public async Task<HttpResponseMessage> CheckAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, SessionRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }
}
