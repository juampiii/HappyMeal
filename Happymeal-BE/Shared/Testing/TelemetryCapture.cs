using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Happymeal.Testing;

/// <summary>
/// The spans and the logs of a service under test, read from the in-memory exporters that <see cref="AttachTo"/>
/// adds to the shared setup of the service (<c>AddHappymealObservability</c>), after its own processors, so they see
/// what an exporter would send. It adds no exporter to the network.
/// </summary>
public sealed class TelemetryCapture
{
    public InMemorySpanExporter Spans { get; } = new();

    public InMemoryLogExporter Logs { get; } = new();

    /// <summary>Call it after the registrations of the service, so the processors come after the ones of the setup.</summary>
    public void AttachTo(IServiceCollection services)
    {
        services.ConfigureOpenTelemetryTracerProvider(tracing =>
            tracing.AddProcessor(new SimpleActivityExportProcessor(Spans)));
        services.AddLogging(logging => logging.AddOpenTelemetry(options =>
            options.AddProcessor(new SimpleLogRecordExportProcessor(Logs))));
    }

    /// <summary>
    /// Waits until the condition holds for the spans exported so far, or for ten seconds. A span is exported when it
    /// stops, which can happen after the client has its response. Returns the spans at that moment.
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
}
