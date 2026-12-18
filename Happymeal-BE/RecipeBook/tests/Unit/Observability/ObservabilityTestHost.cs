using System.Diagnostics;
using Happymeal.Observability;
using Happymeal.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Happymeal.UnitTests.Observability;

/// <summary>
/// A small web service on a loopback port with the shared setup and in-memory exporters for spans and logs.
/// It exposes <c>/recipes/{id}</c>, which writes one log line, <c>/fail</c>, which logs an error with an exception that
/// holds an email address, and <c>/health</c>.
/// </summary>
internal sealed class ObservabilityTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly TelemetryCapture _telemetry;

    private ObservabilityTestHost(
        WebApplication app,
        TelemetryCapture telemetry)
    {
        _app = app;
        Spans = telemetry.Spans;
        Logs = telemetry.Logs;
        _telemetry = telemetry;
        Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    }

    public InMemorySpanExporter Spans { get; }

    public InMemoryLogExporter Logs { get; }

    public HttpClient Client { get; }

    public TracerProvider TracerProvider => _app.Services.GetRequiredService<TracerProvider>();

    /// <summary>Sends what the logger provider holds to its exporters, as a shutdown would.</summary>
    public bool FlushLogs() => _app.Services.GetRequiredService<LoggerProvider>().ForceFlush();

    public static async Task<ObservabilityTestHost> StartAsync(
        Dictionary<string, string?> settings,
        string? defaultServiceName = null)
    {
        var telemetry = new TelemetryCapture();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.ClearProviders();
        builder.AddHappymealObservability(defaultServiceName);
        telemetry.AttachTo(builder.Services);

        var app = builder.Build();
        app.MapGet("/recipes/{id:int}", (int id, ILogger<ObservabilityTestHost> logger) =>
        {
            logger.LogInformation("Fetched recipe {RecipeId}", id);
            return Results.Ok(new { id });
        });
        app.MapGet("/fail", (ILogger<ObservabilityTestHost> logger) =>
        {
            logger.LogError(
                new InvalidOperationException("Could not save the household of ana@example.com"),
                "The request failed");
            return Results.Problem();
        });
        app.MapGet("/health", () => Results.Ok());

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new ObservabilityTestHost(app, telemetry);
    }

    public Task<IReadOnlyList<Activity>> WaitForSpansAsync(
        Func<IReadOnlyList<Activity>, bool> condition,
        CancellationToken cancellationToken) =>
        _telemetry.WaitForSpansAsync(condition, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
