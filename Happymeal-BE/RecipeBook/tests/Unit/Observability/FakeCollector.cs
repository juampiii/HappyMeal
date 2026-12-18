using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Happymeal.UnitTests.Observability;

/// <summary>
/// An OTLP/HTTP endpoint on a loopback port that keeps what it receives, per signal (<c>traces</c> or <c>logs</c>).
/// The payload is protobuf; the tests look for the text and the ids that it holds as bytes.
/// </summary>
internal sealed class FakeCollector : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<(string Signal, byte[] Body)> _requests;

    private FakeCollector(
        WebApplication app,
        ConcurrentQueue<(string Signal, byte[] Body)> requests)
    {
        _app = app;
        _requests = requests;
        Endpoint = app.Urls.First();
    }

    public string Endpoint { get; }

    public IReadOnlyList<byte[]> Received(string signal) =>
        [.. _requests.Where(request => request.Signal == signal).Select(request => request.Body)];

    public static async Task<FakeCollector> StartAsync()
    {
        var requests = new ConcurrentQueue<(string Signal, byte[] Body)>();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapPost("/v1/{signal}", async (string signal, HttpContext context) =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body, context.RequestAborted);
            requests.Enqueue((signal, body.ToArray()));
            return Results.Ok();
        });
        await app.StartAsync(TestContext.Current.CancellationToken);

        return new FakeCollector(app, requests);
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
