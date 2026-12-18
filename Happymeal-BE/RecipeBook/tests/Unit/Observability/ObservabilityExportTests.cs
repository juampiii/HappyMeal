using System.Text;
using Happymeal.Testing;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace Happymeal.UnitTests.Observability;

/// <summary>What the service sends to the Collector and what it keeps out of it, read from a fake OTLP endpoint.</summary>
[Collection(ObservabilityCollection.Name)]
public class ObservabilityExportTests
{
    private const string ServiceName = "happymeal-test";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static Dictionary<string, string?> Settings(string? endpoint) => new()
    {
        ["OTEL_SERVICE_NAME"] = ServiceName,
        ["OTEL_EXPORTER_OTLP_ENDPOINT"] = endpoint,
        ["OTEL_TRACES_SAMPLER"] = "parentbased_traceidratio",
        ["OTEL_TRACES_SAMPLER_ARG"] = "1.0"
    };

    private static bool Contains(
        IEnumerable<byte[]> payloads,
        string text) =>
        Contains(payloads, Encoding.UTF8.GetBytes(text));

    private static bool Contains(
        IEnumerable<byte[]> payloads,
        byte[] bytes) =>
        payloads.Any(payload => payload.AsSpan().IndexOf(bytes) >= 0);

    private static async Task SendAndFlushAsync(
        ObservabilityTestHost host,
        string path)
    {
        await host.Client.GetAsync(path, CancellationToken);
        await host.WaitForSpansAsync(
            spans => spans.Any(span => span.Kind == System.Diagnostics.ActivityKind.Server),
            CancellationToken);
        host.FlushLogs().Should().BeTrue();
        host.TracerProvider.ForceFlush().Should().BeTrue();
    }

    [Fact]
    public async Task Export_WhenAnEndpointIsSet_ShouldSendTracesAndLogsWithTheServiceName()
    {
        // Arrange
        await using var collector = await FakeCollector.StartAsync();
        await using var host = await ObservabilityTestHost.StartAsync(Settings(collector.Endpoint));

        // Act
        await SendAndFlushAsync(host, "/recipes/42");

        // Assert
        var traces = collector.Received("traces");
        var logs = collector.Received("logs");
        traces.Should().NotBeEmpty("the tracer exports to the endpoint");
        logs.Should().NotBeEmpty("the log exporter is registered too");
        foreach (var payloads in new[] { traces, logs })
        {
            Contains(payloads, "service.name").Should().BeTrue();
            Contains(payloads, ServiceName).Should().BeTrue();
        }

        Contains(logs, "Fetched recipe 42").Should().BeTrue();
    }

    [Fact]
    public async Task Export_WhenALogIsWrittenInARequest_ShouldSendItWithTheTraceIdOfTheRequest()
    {
        // Arrange
        await using var collector = await FakeCollector.StartAsync();
        await using var host = await ObservabilityTestHost.StartAsync(Settings(collector.Endpoint));

        // Act
        await SendAndFlushAsync(host, "/recipes/42");

        // Assert
        var record = host.Logs.Records.Should().ContainSingle(log => log.Message == "Fetched recipe 42").Subject;
        record.TraceId.Should().NotBe(default(System.Diagnostics.ActivityTraceId));
        Contains(collector.Received("logs"), Convert.FromHexString(record.TraceId.ToHexString())).Should().BeTrue();
    }

    [Fact]
    public async Task Export_WhenNoEndpointIsSet_ShouldSendNothingAndStillAnswer()
    {
        // Arrange
        await using var collector = await FakeCollector.StartAsync();
        await using var host = await ObservabilityTestHost.StartAsync(Settings(endpoint: null));

        // Act
        var response = await host.Client.GetAsync("/recipes/42", CancellationToken);
        host.FlushLogs();

        // Assert
        response.IsSuccessStatusCode.Should().BeTrue();
        collector.Received("traces").Should().BeEmpty();
        collector.Received("logs").Should().BeEmpty();
    }

    [Fact]
    public async Task Export_WhenAnExceptionIsLogged_ShouldSendItsTypeButNeitherItsMessageNorItsStackTrace()
    {
        // Arrange
        await using var collector = await FakeCollector.StartAsync();
        await using var host = await ObservabilityTestHost.StartAsync(Settings(collector.Endpoint));

        // Act
        await SendAndFlushAsync(host, "/fail");

        // Assert
        var logs = collector.Received("logs");
        Contains(logs, "The request failed").Should().BeTrue();
        Contains(logs, "exception.type").Should().BeTrue();
        Contains(logs, "System.InvalidOperationException").Should().BeTrue();
        Contains(logs, "ana@example.com").Should().BeFalse();
        Contains(logs, "exception.message").Should().BeFalse();
        Contains(logs, "exception.stacktrace").Should().BeFalse();
        var record = host.Logs.Records.Should().ContainSingle(log => log.Message == "The request failed").Subject;
        record.Exception.Should().BeNull();
        record.Texts().Should().NotContain(text => text.Contains("ana@example.com"));
    }

    [Fact]
    public async Task Log_WhenConfigurationAsksForAspNetCoreInformation_ShouldNotExportRequestStarting()
    {
        // Arrange: every level is lowered, for all providers and for this one, down to the category that logs the request
        var settings = Settings(endpoint: null);
        foreach (var scope in new[] { "Logging:LogLevel", "Logging:OpenTelemetry:LogLevel" })
        {
            settings[$"{scope}:Default"] = "Trace";
            settings[$"{scope}:Microsoft.AspNetCore"] = "Trace";
            settings[$"{scope}:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace";
        }

        await using var host = await ObservabilityTestHost.StartAsync(settings);

        // Act
        await host.Client.GetAsync("/recipes/7?email=ana%40example.com&token=s3cr3t", CancellationToken);
        await host.WaitForSpansAsync(
            spans => spans.Any(span => span.Kind == System.Diagnostics.ActivityKind.Server),
            CancellationToken);

        // Assert
        var records = host.Logs.Records;
        records.Should().Contain(log => log.Message == "Fetched recipe 7");
        records.Should().NotContain(log => log.Category!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        records.SelectMany(log => log.Texts()).Should()
            .NotContain(text => text.Contains("s3cr3t") || text.Contains("example.com"));
    }

    [Fact]
    public async Task Resource_WhenNoServiceNameIsConfigured_ShouldUseTheDefaultOfTheService()
    {
        // Arrange
        var settings = Settings(endpoint: null);
        settings["OTEL_SERVICE_NAME"] = null;
        await using var host = await ObservabilityTestHost.StartAsync(settings, "happymeal-default");

        // Act
        var attributes = host.TracerProvider.GetResource().Attributes
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);

        // Assert
        attributes["service.name"].Should().Be("happymeal-default");
    }

    [Fact]
    public async Task Resource_WhenServiceNameIsConfiguredAndThereIsADefault_ShouldUseTheConfiguredName()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings(endpoint: null), "happymeal-default");

        // Act
        var attributes = host.TracerProvider.GetResource().Attributes
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);

        // Assert
        attributes["service.name"].Should().Be(ServiceName);
    }
}
