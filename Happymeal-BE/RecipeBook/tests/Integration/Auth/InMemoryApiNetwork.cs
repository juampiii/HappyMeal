using Microsoft.AspNetCore.TestHost;
using System.Collections.Concurrent;

namespace Happymeal.IntegrationTests.Auth;

/// <summary>
/// Stands for the network between a service and the API: only <see cref="ApiAddress"/> resolves, to the API host
/// that is currently there. Replacing that host is how a test replaces the API without changing its address.
/// </summary>
internal sealed class InMemoryApiNetwork : HttpMessageHandler
{
    public static readonly Uri ApiAddress = new("http://happymeal-api:8080");

    private readonly ConcurrentQueue<string> _requestedUris = new();
    private HttpMessageInvoker _api;

    public InMemoryApiNetwork(TestServer api)
    {
        _api = new HttpMessageInvoker(api.CreateHandler());
    }

    public IReadOnlyCollection<string> RequestedUris => _requestedUris;

    public void ReplaceApi(TestServer api)
    {
        _api = new HttpMessageInvoker(api.CreateHandler());
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        if (uri.GetLeftPart(UriPartial.Authority) != ApiAddress.GetLeftPart(UriPartial.Authority))
        {
            throw new HttpRequestException($"Nothing listens at '{uri}'.");
        }

        _requestedUris.Enqueue(uri.ToString());
        return _api.SendAsync(request, cancellationToken);
    }
}
