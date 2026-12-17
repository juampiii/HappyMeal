using Happymeal.MenuPlanning.Infrastructure.Configuration;
using Happymeal.Testing;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net.Http.Headers;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>
/// The service against a real database and a network that carries its requests to <see cref="FakeApi"/>. Each instance
/// is a new host: it has read no key yet, as a service that has just started. It consumes messages only when
/// <c>messaging</c> holds the settings of a broker (or any other setting). A <paramref name="timeProvider"/> stands
/// in for the clock. When there is a <paramref name="telemetry"/>, it keeps the spans and the logs of the service.
/// </summary>
internal sealed class MenuPlanningService(
    string connectionString,
    ApiNetwork network,
    IReadOnlyDictionary<string, string?>? messaging = null,
    TimeProvider? timeProvider = null,
    TelemetryCapture? telemetry = null)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{ServiceExtensions.ConnectionStringName}", connectionString);
        builder.UseSetting("Authentication:ApiAddress", ApiNetwork.ApiAddress.ToString());
        foreach (var (key, value) in messaging ?? new Dictionary<string, string?>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            telemetry?.AttachTo(services);

            if (timeProvider is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(timeProvider);
            }

            services.AddControllers().AddApplicationPart(typeof(SessionProbeController).Assembly);
            services.Configure<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme,
                options => options.BackchannelHttpHandler = network);
        });
    }

    public async Task<HttpResponseMessage> GetSessionProbeAsync(string? accessToken)
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/test/session");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
