using System.Diagnostics;
using System.Net;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Happymeal.MenuPlanning.IntegrationTests.Menus;

namespace Happymeal.MenuPlanning.IntegrationTests.Observability;

/// <summary>
/// The traces and the logs of the service on a real database, read from the in-memory exporters of the shared setup.
/// Each test sends its own trace id and reads that trace.
/// </summary>
public class TelemetryTests(MenuPlanningDatabaseFixture database) : MenuApiTestBase(database)
{
    private const string SecretQuery = "email=ana%40example.com&token=s3cr3t-query";
    private const string SecretCookie = "s3cr3t-cookie";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private async Task<(ActivityTraceId TraceId, HttpResponseMessage Response, string Token)> GetAsync(string url)
    {
        var traceId = ActivityTraceId.CreateRandom();
        var token = string.Empty;
        var response = await Api.SendAsync(
            MenuApiHarness.NewMember(),
            HttpMethod.Get,
            url,
            customize: request =>
            {
                token = request.Headers.Authorization!.Parameter!;
                request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
                request.Headers.Add("Cookie", $"session={SecretCookie}");
            });
        await Api.Telemetry.WaitForSpansAsync(
            spans => spans.Any(span => span.TraceId == traceId && span.Kind == ActivityKind.Server),
            CancellationToken);

        return (traceId, response, token);
    }

    private IReadOnlyList<Activity> SpansOf(ActivityTraceId traceId) =>
        [.. Api.Telemetry.Spans.Spans.Where(span => span.TraceId == traceId)];

    private static bool IsDescendantOf(
        Activity span,
        Activity ancestor,
        IReadOnlyList<Activity> trace)
    {
        for (var parent = span.ParentSpanId; parent != default;)
        {
            if (parent == ancestor.SpanId)
            {
                return true;
            }

            parent = trace.FirstOrDefault(candidate => candidate.SpanId == parent)?.ParentSpanId ?? default;
        }

        return false;
    }

    [Fact]
    public async Task Request_WhenItReadsTheDatabase_ShouldBeATraceWithItsRouteAndItsDatabaseSpan()
    {
        // Act
        var (traceId, response, _) = await GetAsync($"/api/menus/{MenuApiHarness.CurrentWeek}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var trace = SpansOf(traceId);
        var server = trace.Should().ContainSingle(span => span.Kind == ActivityKind.Server).Subject;
        server.GetTagItem("http.request.method").Should().Be("GET");
        server.GetTagItem("http.route").Should().Be("api/menus/{weekStart}");
        server.GetTagItem("http.response.status_code").Should().Be(200);
        var databaseSpans = trace.Where(span => span.Kind == ActivityKind.Client
            && (span.GetTagItem("db.system.name") ?? span.GetTagItem("db.system")) as string == "postgresql").ToList();
        databaseSpans.Should().NotBeEmpty("the request reads the database");
        databaseSpans.Should().AllSatisfy(span => IsDescendantOf(span, server, trace).Should().BeTrue());
    }

    [Fact]
    public async Task Request_WhenItLogs_ShouldCarryItsTraceIdInTheLogsOfTheRequest()
    {
        // Act
        var (traceId, response, _) = await GetAsync("/test/telemetry");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var trace = SpansOf(traceId);
        var logs = Api.Telemetry.Logs.Records.Where(record => record.TraceId == traceId).ToList();
        logs.Should().Contain(record => record.Message == TelemetryProbeController.LoggedMessage);
        logs.Should().AllSatisfy(record => trace.Should().Contain(span => span.SpanId == record.SpanId));
    }

    [Fact]
    public async Task Request_WhenItHasAQueryStringAnAuthorizationHeaderAndACookie_ShouldLeaveNoneOfThemInSpansOrLogs()
    {
        // Act
        var (traceId, response, token) = await GetAsync($"/test/telemetry?{SecretQuery}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SpansOf(traceId).Should().NotBeEmpty();
        Api.Telemetry.Logs.Records.Should().Contain(record => record.TraceId == traceId);
        string[] secrets = [token, SecretCookie, "s3cr3t-query", "ana@example.com", "ana%40example.com"];
        var spanTexts = Api.Telemetry.Spans.Spans
            .SelectMany(span => span.TagObjects.SelectMany(tag => new[] { tag.Key, tag.Value?.ToString() })
                .Concat(span.Events.SelectMany(item => item.Tags.Select(tag => tag.Value?.ToString())))
                .Append(span.DisplayName)
                .Append(span.StatusDescription))
            .OfType<string>();
        var logTexts = Api.Telemetry.Logs.Records.SelectMany(record => record.Texts());
        foreach (var secret in secrets)
        {
            spanTexts.Should().NotContain(text => text.Contains(secret), $"'{secret}' must not be in a span");
            logTexts.Should().NotContain(text => text.Contains(secret), $"'{secret}' must not be in a log");
        }

        var tagKeys = Api.Telemetry.Spans.Spans.SelectMany(span => span.TagObjects.Select(tag => tag.Key)).ToList();
        tagKeys.Should().NotContain(key => key.Contains(".header.") || key == "url.query");
    }

    [Fact]
    public async Task Request_WhenTheCollectorIsUnreachable_ShouldBeAnsweredAsUsual()
    {
        // Arrange: the exporters are registered, and nothing listens at their address
        await using var api = new MenuApiHarness(Database);
        await api.StartAsync(new Dictionary<string, string?> { ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1" });

        // Act
        var response = await api.GetWeekResponseAsync(MenuApiHarness.NewMember(), MenuApiHarness.CurrentWeek);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
