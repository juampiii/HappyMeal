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
/// A span of Npgsql with no parent (the polling of the outbox, a message handled without a trace) is dropped by
/// <see cref="NpgsqlRootSpanProcessor"/>, so that it does not become a trace of one span.
/// The tags of the spans are scrubbed by <see cref="SensitiveDataProcessor"/>. The exception of a log record is
/// reduced to its type by <see cref="SensitiveLogRecordProcessor"/>, and the log records of ASP.NET Core below
/// <c>Warning</c> never reach the exporter (see <see cref="ExcludedLogCategories"/>). The exception events of spans
/// are not scrubbed: they carry the type and the message, and the contract says that a message holds no personal data.
/// </summary>
public static class ObservabilityExtensions
{
    internal const string ServiceNameKey = "OTEL_SERVICE_NAME";
    internal const string EndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    // Name of the ActivitySource of Happymeal.Messaging (MessagingTelemetry.SourceName). It is written here because this
    // project does not reference the messaging library; a test keeps both in step.
    internal const string MessagingSourceName = "Happymeal.Messaging";

    // The probes of the container health check would fill the traces with one request every few seconds.
    private const string HealthPath = "/health";

    /// <summary>
    /// The "Request starting" message of ASP.NET Core (Information, category <c>Microsoft.AspNetCore.Hosting.Diagnostics</c>)
    /// carries the whole path and query string, which can hold anything a client sends. The services keep it out of
    /// their logs with the level of <c>Microsoft.AspNetCore</c> in <c>appsettings.json</c>; these rules make the
    /// OTLP exporter independent of that setting. They are rules of this provider only, added after the ones read from
    /// configuration, so a level in the <c>Logging</c> section cannot lower them. The longer category is there because
    /// a rule for a longer category in configuration would win over the shorter one.
    /// </summary>
    internal static readonly string[] ExcludedLogCategories =
    [
        "Microsoft.AspNetCore",
        "Microsoft.AspNetCore.Hosting.Diagnostics"
    ];

    /// <param name="builder">The host builder of the service.</param>
    /// <param name="defaultServiceName">
    /// The <c>service.name</c> when <c>OTEL_SERVICE_NAME</c> is not set. Without it, the name of the application.
    /// </param>
    public static TBuilder AddHappymealObservability<TBuilder>(
        this TBuilder builder,
        string? defaultServiceName = null)
        where TBuilder : IHostApplicationBuilder
    {
        var exportToOtlp = IsExportConfigured(builder.Configuration);
        var serviceName = builder.Configuration[ServiceNameKey];
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            serviceName = string.IsNullOrWhiteSpace(defaultServiceName)
                ? builder.Environment.ApplicationName
                : defaultServiceName;
        }

        builder.Logging.AddOpenTelemetry(options =>
        {
            // The trace id and the span id travel in the native fields of the log record.
            options.IncludeFormattedMessage = true;
            options.ParseStateValues = true;
            options.IncludeScopes = false;
            // First, so that the exporters that are added later see the record without the exception.
            options.AddProcessor(new SensitiveLogRecordProcessor());
        });

        foreach (var category in ExcludedLogCategories)
        {
            builder.Logging.AddFilter<OpenTelemetryLoggerProvider>(category, LogLevel.Warning);
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    // First, so that the exporters added later do not see the spans that it drops.
                    .AddProcessor(new NpgsqlRootSpanProcessor())
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.RecordException = true;
                        options.Filter = context => !context.Request.Path.StartsWithSegments(HealthPath);
                    })
                    .AddHttpClientInstrumentation(options => options.RecordException = true)
                    .AddNpgsql()
                    .AddSource(MessagingSourceName)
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
