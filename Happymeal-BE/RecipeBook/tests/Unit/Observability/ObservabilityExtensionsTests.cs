using System.Diagnostics;
using Happymeal.Observability;
using Microsoft.Extensions.Configuration;
using OpenTelemetry;

namespace Happymeal.UnitTests.Observability;

[Collection(ObservabilityCollection.Name)]
public class ObservabilityExtensionsTests
{
    private const string SecretQuery = "email=ana%40example.com&token=s3cr3t";
    private const string SampledParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
    private const string NotSampledParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-00";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static Dictionary<string, string?> Settings(
        string? sampler = "parentbased_traceidratio",
        string? ratio = "1.0") => new()
        {
            ["OTEL_SERVICE_NAME"] = "happymeal-test",
            ["OTEL_TRACES_SAMPLER"] = sampler,
            ["OTEL_TRACES_SAMPLER_ARG"] = ratio
        };

    // A span is exported when it stops, which can happen after the client has the response.
    private static async Task<Activity> ServerSpanAsync(ObservabilityTestHost host)
    {
        var spans = await host.WaitForSpansAsync(
            spans => spans.Any(span => span.Kind == ActivityKind.Server),
            CancellationToken);
        return spans.Single(span => span.Kind == ActivityKind.Server);
    }

    // The HTTP client instrumentation is global to the process, so tests of other classes that use an HttpClient
    // add client spans too. Only the spans of the request under test are selected, by the end of its URL.
    private static bool IsClientSpanOf(Activity span, string path) =>
        span.Kind == ActivityKind.Client && span.GetTagItem("url.full") is string url && url.EndsWith(path, StringComparison.Ordinal);

    private static async Task<IReadOnlyList<Activity>> ClientSpansAsync(
        ObservabilityTestHost host,
        string path)
    {
        var spans = await host.WaitForSpansAsync(
            spans => spans.Any(span => IsClientSpanOf(span, path)),
            CancellationToken);
        return [.. spans.Where(span => IsClientSpanOf(span, path))];
    }

    // Sends a request that is recorded and waits for its span. The requests sent before it ended before it started
    // (one connection, one request at a time), so their spans, if they exist, are exported by then.
    private static async Task<IReadOnlyList<Activity>> SpansAfterSentinelAsync(ObservabilityTestHost host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/recipes/999");
        request.Headers.Add("traceparent", SampledParent);
        using (SuppressInstrumentationScope.Begin())
        {
            await host.Client.SendAsync(request, CancellationToken);
        }

        return await host.WaitForSpansAsync(
            spans => spans.Any(span => span.Kind == ActivityKind.Server && span.GetTagItem("url.path") as string == "/recipes/999"),
            CancellationToken);
    }

    [Fact]
    public async Task Request_WhenServiceIsConfigured_ShouldRecordAServerSpanWithRouteAndStatus()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        var response = await host.Client.GetAsync("/recipes/42", CancellationToken);

        // Assert
        response.EnsureSuccessStatusCode();
        var span = await ServerSpanAsync(host);
        span.GetTagItem("http.route").Should().Be("/recipes/{id:int}");
        span.GetTagItem("http.request.method").Should().Be("GET");
        span.GetTagItem("http.response.status_code").Should().Be(200);
        span.GetTagItem("url.path").Should().Be("/recipes/42");
    }

    [Fact]
    public async Task Resource_WhenServiceNameIsConfigured_ShouldUseItAsServiceName()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        var attributes = host.TracerProvider.GetResource().Attributes
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value);

        // Assert
        attributes["service.name"].Should().Be("happymeal-test");
    }

    [Fact]
    public async Task Request_WhenItCallsAnotherServiceOverHttp_ShouldRecordAClientSpan()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        await host.Client.GetAsync("/recipes/1", CancellationToken);
        var clientSpans = await ClientSpansAsync(host, "/recipes/1");

        // Assert
        clientSpans.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Request_WhenItCarriesQueryHeadersAndCookies_ShouldKeepThemOutOfTheSpans()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/recipes/7?{SecretQuery}");
        request.Headers.Add("Authorization", "Bearer s3cr3t-token");
        request.Headers.Add("Cookie", "session=s3cr3t-cookie");

        // Act
        var response = await host.Client.SendAsync(request, CancellationToken);

        // Assert
        response.EnsureSuccessStatusCode();
        await ServerSpanAsync(host);
        await ClientSpansAsync(host, "/recipes/7");
        var spans = host.Spans.Spans;
        var tags = spans.SelectMany(span => span.TagObjects).ToList();
        tags.Should().NotContain(tag => tag.Key == "url.query");
        tags.Should().NotContain(tag => tag.Key.Contains(".header."));
        tags.Select(tag => tag.Value?.ToString()).Should()
            .NotContain(value => value != null && (value.Contains("s3cr3t") || value.Contains("example.com")));
    }

    [Fact]
    public async Task Request_WhenClientCallHasAQueryString_ShouldRecordTheUrlWithoutIt()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        await host.Client.GetAsync($"/recipes/7?{SecretQuery}", CancellationToken);
        var clientSpans = await ClientSpansAsync(host, "/recipes/7");

        // Assert
        var clientSpan = clientSpans.Single();
        clientSpan.GetTagItem("url.full").Should().BeOfType<string>().Which.Should().EndWith("/recipes/7");
    }

    [Fact]
    public async Task Request_WhenItCarriesAUserAgent_ShouldKeepItAndTheCallerAddressOutOfTheServerSpan()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/recipes/7");
        request.Headers.Add("User-Agent", "Mozilla/5.0 (ana-phone)");

        // Act
        await host.Client.SendAsync(request, CancellationToken);
        var span = await ServerSpanAsync(host);

        // Assert
        var keys = span.TagObjects.Select(tag => tag.Key).ToList();
        keys.Should().NotContain(
        [
            "user_agent.original",
            "http.user_agent",
            "client.address",
            "client.port",
            "network.peer.address",
            "net.peer.ip",
            "net.sock.peer.addr"
        ]);
        span.TagObjects.Select(tag => tag.Value?.ToString()).Should()
            .NotContain(value => value != null && value.Contains("ana-phone"));
    }

    [Fact]
    public async Task Request_WhenItIsAHealthProbe_ShouldNotRecordAServerSpan()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        await host.Client.GetAsync("/health", CancellationToken);

        // Assert
        var spans = await SpansAfterSentinelAsync(host);
        spans.Where(span => span.Kind == ActivityKind.Server).Should()
            .ContainSingle().Which.GetTagItem("url.path").Should().Be("/recipes/999");
    }

    [Fact]
    public async Task Log_WhenWrittenInsideARequest_ShouldCarryTheTraceAndSpanIds()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings());

        // Act
        await host.Client.GetAsync("/recipes/42", CancellationToken);

        // Assert
        var span = await ServerSpanAsync(host);
        var record = host.Logs.Records.Should().ContainSingle(log => log.Message == "Fetched recipe 42").Subject;
        record.TraceId.Should().Be(span.TraceId);
        record.SpanId.Should().Be(span.SpanId);
    }

    [Fact]
    public async Task Request_WhenRatioIsZeroAndThereIsNoParent_ShouldNotRecordSpans()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings(ratio: "0"));

        // Act
        await host.Client.GetAsync("/recipes/1", CancellationToken);

        // Assert
        var spans = await SpansAfterSentinelAsync(host);
        spans.Where(span => span.Kind == ActivityKind.Server).Should()
            .ContainSingle().Which.GetTagItem("url.path").Should().Be("/recipes/999");
    }

    [Fact]
    public async Task Request_WhenParentIsSampled_ShouldJoinItsTraceWhateverTheRatio()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings(ratio: "0"));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/recipes/1");
        request.Headers.Add("traceparent", SampledParent);

        // Act
        using (SuppressInstrumentationScope.Begin())
        {
            await host.Client.SendAsync(request, CancellationToken);
        }

        var span = await ServerSpanAsync(host);

        // Assert
        span.TraceId.ToString().Should().Be("0af7651916cd43dd8448eb211c80319c");
    }

    [Fact]
    public async Task Request_WhenParentIsNotSampled_ShouldNotRecordTheServerSpanWhateverTheRatio()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings(ratio: "1.0"));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/recipes/1");
        request.Headers.Add("traceparent", NotSampledParent);

        // Act
        using (SuppressInstrumentationScope.Begin())
        {
            await host.Client.SendAsync(request, CancellationToken);
        }

        // Assert
        var spans = await SpansAfterSentinelAsync(host);
        spans.Where(span => span.Kind == ActivityKind.Server).Should()
            .ContainSingle().Which.GetTagItem("url.path").Should().Be("/recipes/999");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("http://otel-collector:4318", true)]
    public void IsExportConfigured_WhenEndpointVariableIs_ShouldMatch(
        string? endpoint,
        bool expected)
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OTEL_EXPORTER_OTLP_ENDPOINT"] = endpoint })
            .Build();

        // Act
        var configured = ObservabilityExtensions.IsExportConfigured(configuration);

        // Assert
        configured.Should().Be(expected);
    }

    [Fact]
    public async Task Request_WhenTheCollectorIsDown_ShouldStillBeAnswered()
    {
        // Arrange
        var settings = Settings();
        settings["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1";
        await using var host = await ObservabilityTestHost.StartAsync(settings);

        // Act
        var response = await host.Client.GetAsync("/recipes/1", CancellationToken);

        // Assert
        response.IsSuccessStatusCode.Should().BeTrue();
    }
}
