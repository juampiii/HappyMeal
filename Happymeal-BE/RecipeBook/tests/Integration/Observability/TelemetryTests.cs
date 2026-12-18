using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;

namespace Happymeal.IntegrationTests.Observability;

/// <summary>
/// The traces and the logs of the API on a real database, read from the in-memory exporters of the shared setup.
/// The spans of the whole collection share one capture, so each test sends its own trace id and reads that trace,
/// once per span id.
/// </summary>
public class TelemetryTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string SecretQuery = "email=ana%40example.com&token=s3cr3t-query";
    private const string SecretCookie = "s3cr3t-cookie";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private async Task<(ActivityTraceId TraceId, HttpResponseMessage Response)> PostRecipeAsync(string query)
    {
        var traceId = ActivityTraceId.CreateRandom();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/recipes?{query}")
        {
            Content = JsonContent.Create(new CreateRecipeRequestDto(
                Id: null, Name: "Burger", Ingredients: [new("Beef")], Steps: ["Cook"]))
        };
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        request.Headers.Add("Cookie", $"session={SecretCookie}");

        var response = await Client.SendAsync(request, CancellationToken);
        await Factory.Telemetry.WaitForSpansAsync(
            spans => spans.Any(span => span.TraceId == traceId && span.Kind == ActivityKind.Server),
            CancellationToken);

        return (traceId, response);
    }

    // One span once, whatever the number of providers that exported it: the ActivitySource of ASP.NET Core is shared by
    // every host of the process, so a second live host could export the same span into this capture.
    private IReadOnlyList<Activity> SpansOf(ActivityTraceId traceId) =>
        [.. Factory.Telemetry.Spans.Spans.Where(span => span.TraceId == traceId).DistinctBy(span => span.SpanId)];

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
    public async Task Request_WhenItWritesToTheDatabase_ShouldBeATraceWithItsRouteAndItsDatabaseSpan()
    {
        // Act
        var (traceId, response) = await PostRecipeAsync("page=1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var trace = SpansOf(traceId);
        var server = trace.Should().ContainSingle(span => span.Kind == ActivityKind.Server).Subject;
        server.GetTagItem("http.request.method").Should().Be("POST");
        server.GetTagItem("http.route").Should().Be("api/recipes");
        server.GetTagItem("http.response.status_code").Should().Be(201);
        var databaseSpans = trace.Where(span => span.Kind == ActivityKind.Client
            && (span.GetTagItem("db.system.name") ?? span.GetTagItem("db.system")) as string == "postgresql").ToList();
        databaseSpans.Should().NotBeEmpty("the request reads and writes the database");
        databaseSpans.Should().AllSatisfy(span => IsDescendantOf(span, server, trace).Should().BeTrue());
    }

    [Fact]
    public async Task Command_WhenNoActivityIsCurrent_ShouldExportNoDatabaseSpan()
    {
        // Arrange
        Activity.Current = null;

        // Act: as the polling of the outbox does, with no request and no span around the command
        var count = await QueryAsync(dbContext => dbContext.Recipes.CountAsync(CancellationToken));

        // Assert
        count.Should().Be(0);
        Factory.Telemetry.Spans.Spans.Should().NotContain(
            span => span.Source.Name == "Npgsql" && span.ParentSpanId == default,
            "a database span that would start a trace is dropped");
    }

    [Fact]
    public async Task Command_WhenItRunsInsideAPublishingSpan_ShouldExportTheDatabaseSpanInItsTrace()
    {
        // Arrange
        Activity.Current = null;
        using var source = new ActivitySource(MessagingTelemetry.SourceName);
        ActivityTraceId traceId;

        // Act
        using (var publishing = source.StartActivity("recipe.published publish", ActivityKind.Producer))
        {
            traceId = publishing!.TraceId;
            await QueryAsync(dbContext => dbContext.Recipes.CountAsync(CancellationToken));
        }

        // Assert
        var trace = SpansOf(traceId);
        var publishingSpan = trace.Should().ContainSingle(span => span.Source.Name == MessagingTelemetry.SourceName).Subject;
        trace.Where(span => span.Source.Name == "Npgsql").Should().NotBeEmpty()
            .And.AllSatisfy(span => IsDescendantOf(span, publishingSpan, trace).Should().BeTrue());
    }

    [Fact]
    public async Task Request_WhenItLogs_ShouldCarryItsTraceIdInTheLogsOfTheRequest()
    {
        // Act
        var (traceId, response) = await PostRecipeAsync("page=1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var trace = SpansOf(traceId);
        var logs = Factory.Telemetry.Logs.Records.Where(record => record.TraceId == traceId).ToList();
        logs.Should().Contain(record => record.Message!.Contains("created with name Burger"));
        logs.Should().AllSatisfy(record => trace.Should().Contain(span => span.SpanId == record.SpanId));
    }

    [Fact]
    public async Task Request_WhenItHasAQueryStringAnAuthorizationHeaderAndACookie_ShouldLeaveNoneOfThemInSpansOrLogs()
    {
        // Arrange
        var token = Client.DefaultRequestHeaders.Authorization!.Parameter!;

        // Act
        var (traceId, response) = await PostRecipeAsync(SecretQuery);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        SpansOf(traceId).Should().NotBeEmpty();
        string[] secrets = [token, SecretCookie, "s3cr3t-query", "ana@example.com", "ana%40example.com", DefaultMemberEmail];
        var spanTexts = Factory.Telemetry.Spans.Spans
            .SelectMany(span => span.TagObjects.SelectMany(tag => new[] { tag.Key, tag.Value?.ToString() })
                .Concat(span.Events.SelectMany(item => item.Tags.Select(tag => tag.Value?.ToString())))
                .Append(span.DisplayName)
                .Append(span.StatusDescription))
            .OfType<string>();
        var logTexts = Factory.Telemetry.Logs.Records.SelectMany(record => record.Texts());
        foreach (var secret in secrets)
        {
            spanTexts.Should().NotContain(text => text.Contains(secret), $"'{secret}' must not be in a span");
            logTexts.Should().NotContain(text => text.Contains(secret), $"'{secret}' must not be in a log");
        }

        var tagKeys = Factory.Telemetry.Spans.Spans.SelectMany(span => span.TagObjects.Select(tag => tag.Key)).ToList();
        tagKeys.Should().NotContain(key => key.Contains(".header.") || key == "url.query");
    }

    [Fact]
    public async Task Request_WhenTheCollectorIsUnreachable_ShouldBeAnsweredAsUsual()
    {
        // Arrange: the exporters are registered, and nothing listens at their address
        await using var api = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1"));
        using var client = api.CreateClient();
        Authenticate(client);

        // Act
        var response = await client.GetAsync("api/recipes", CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
