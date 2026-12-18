using System.Diagnostics;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.Results;
using Happymeal.Infrastructure.Recognition;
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
using OpenTelemetry.Trace;

namespace Happymeal.UnitTests.Observability;

/// <summary>The call to the recognizer: the real Refit client, the real HTTP stack and the shared setup.</summary>
[Collection(ObservabilityCollection.Name)]
public class RecognizerTracingTests
{
    private static readonly ActivitySource TestSource = new("Happymeal.UnitTests.RecognizerTracing");

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    /// <summary>A recognizer on a loopback port that keeps the headers of the call it receives.</summary>
    private static async Task<(WebApplication App, List<string?> TraceParents)> StartRecognizerAsync()
    {
        var traceParents = new List<string?>();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapPost("/recognize", (HttpContext context) =>
        {
            lock (traceParents)
            {
                traceParents.Add(context.Request.Headers["traceparent"].FirstOrDefault());
            }

            return Results.Json(new { lines = Array.Empty<object>() });
        });
        await app.StartAsync(CancellationToken);

        return (app, traceParents);
    }

    [Fact]
    public async Task Recognize_WhenCalledInsideATrace_ShouldRecordAClientSpanAndSendItsTraceparent()
    {
        // Arrange
        var (recognizer, traceParents) = await StartRecognizerAsync();
        await using var recognizerApp = recognizer;
        var telemetry = new TelemetryCapture();
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OTEL_SERVICE_NAME"] = "happymeal-test",
            [RecognizerServiceExtensions.BaseUrlKey] = recognizer.Urls.First()
        });
        builder.AddHappymealObservability();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(TestSource.Name));
        telemetry.AttachTo(builder.Services);
        builder.Services.AddIngredientRecognizer(builder.Configuration);
        using var host = builder.Build();
        await host.StartAsync(CancellationToken);

        // Act
        Activity parent;
        Result<IReadOnlyList<RecognizedIngredientDto>> result;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var started = TestSource.StartActivity("parent");
            parent = started!;
            result = await scope.ServiceProvider.GetRequiredService<IIngredientRecognizer>()
                .RecognizeAsync("200 g de harina", CancellationToken);
        }

        // Assert
        result.IsSuccess.Should().BeTrue();
        var spans = await telemetry.WaitForSpansAsync(
            all => all.Any(span => span.Kind == ActivityKind.Client && span.TraceId == parent.TraceId),
            CancellationToken);
        var client = spans.Single(span => span.Kind == ActivityKind.Client && span.TraceId == parent.TraceId);
        client.ParentSpanId.Should().Be(parent.SpanId);
        client.GetTagItem("http.request.method").Should().Be("POST");
        client.GetTagItem("url.full").Should().BeOfType<string>().Which.Should().EndWith("/recognize");
        var traceParent = traceParents.Should().ContainSingle().Subject;
        traceParent.Should().StartWith($"00-{client.TraceId}-{client.SpanId}-");
        // The flags are a hexadecimal byte; the lowest bit says that the trace is sampled.
        (Convert.ToInt32(traceParent[^2..], 16) & 1).Should().Be(1);
    }
}
