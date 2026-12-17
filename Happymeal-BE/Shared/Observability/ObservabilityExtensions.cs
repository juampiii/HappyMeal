using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Happymeal.Observability;

/// <summary>
/// One setup call that makes a service produce traces and logs for OpenTelemetry. It reads the standard
/// <c>OTEL_*</c> variables: <c>OTEL_SERVICE_NAME</c>, <c>OTEL_TRACES_SAMPLER</c> and <c>OTEL_TRACES_SAMPLER_ARG</c>
/// (the SDK reads the sampler itself; <c>parentbased_traceidratio</c> is the value the stack sets), and
/// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>. Without an endpoint nothing is exported, so <c>dotnet run</c> and the tests
/// behave as before.
/// The tags of the spans are scrubbed by <see cref="SensitiveDataProcessor"/>. Exception events of spans and log
/// records are not scrubbed: what they carry is covered by the rule that messages hold no personal data.
/// </summary>
public static class ObservabilityExtensions
{
    internal const string ServiceNameKey = "OTEL_SERVICE_NAME";
    internal const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    // The probes of the container health check would fill the traces with one request every few seconds.
    private const string HealthPath = "/health";

    public static TBuilder AddHappymealObservability<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var exportToOtlp = IsExportConfigured(builder.Configuration);
        var serviceName = builder.Configuration[ServiceNameKey];
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            serviceName = builder.Environment.ApplicationName;
        }

        builder.Logging.AddOpenTelemetry(options =>
        {
            // The trace id and the span id travel in the native fields of the log record.
            options.IncludeFormattedMessage = true;
            options.ParseStateValues = true;
            options.IncludeScopes = false;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = true;
                        options.Filter = context => !context.Request.Path.StartsWithSegments(HealthPath);
                    })
                    .AddHttpClientInstrumentation(options => options.RecordException = true)
                    .AddNpgsql()
                    .AddProcessor(new SensitiveDataProcessor());

                if (exportToOtlp)
                {
                    tracing.AddOtlpExporter(ConfigureExporter);
                }
            });

        if (exportToOtlp)
        {
            builder.Services.Configure<OpenTelemetryLoggerOptions>(options => options.AddOtlpExporter(ConfigureExporter));
        }

        return builder;
    }

    /// <summary>The exporter is registered only when the endpoint variable has a value.</summary>
    internal static bool IsExportConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration[EndpointKey]);

    // The endpoint itself comes from OTEL_EXPORTER_OTLP_ENDPOINT, so the SDK adds the path of each signal.
    private static void ConfigureExporter(OtlpExporterOptions options) =>
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
}
