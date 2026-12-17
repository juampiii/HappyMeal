using System.Diagnostics;
using Happymeal.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Happymeal.UnitTests.Observability;

/// <summary>
/// A small web service on a loopback port with the shared setup and in-memory exporters for spans and logs.
/// It exposes <c>/recipes/{id}</c>, which writes one log line, and <c>/health</c>.
/// </summary>
internal sealed class ObservabilityTestHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private ObservabilityTestHost(
        WebApplication app,
        InMemorySpanExporter spans,
        InMemoryLogExporter logs)
    {
        _app = app;
        Spans = spans;
        Logs = logs;
        Client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    }

    public InMemorySpanExporter Spans { get; }

    public InMemoryLogExporter Logs { get; }

    public HttpClient Client { get; }

    public TracerProvider TracerProvider => _app.Services.GetRequiredService<TracerProvider>();

    public static async Task<ObservabilityTestHost> StartAsync(Dictionary<string, string?> settings)
    {
        var spans = new InMemorySpanExporter();
        var logs = new InMemoryLogExporter();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Logging.ClearProviders();
        builder.AddHappymealObservability();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing =>
            tracing.AddProcessor(new SimpleActivityExportProcessor(spans)));
        builder.Logging.AddOpenTelemetry(options =>
            options.AddProcessor(new SimpleLogRecordExportProcessor(logs)));

        var app = builder.Build();
        app.MapGet("/recipes/{id:int}", (int id, ILogger<ObservabilityTestHost> logger) =>
        {
            logger.LogInformation("Fetched recipe {RecipeId}", id);
            return Results.Ok(new { id });
        });
        app.MapGet("/health", () => Results.Ok());

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new ObservabilityTestHost(app, spans, logs);
    }

    /// <summary>
    /// Waits until the condition holds for the spans exported so far, or until the timeout. A span is exported when
    /// it stops, which can happen after the client has its response. Returns the spans at that moment.
    /// </summary>
    public async Task<IReadOnlyList<Activity>> WaitForSpansAsync(
        Func<IReadOnlyList<Activity>, bool> condition,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            while (!condition(Spans.Spans))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5), timeout.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Timeout: the caller's assertion reports what was exported.
        }

        return Spans.Spans;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
