using Microsoft.AspNetCore.TestHost;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>
/// Stands for the network between the service and the API: only <see cref="ApiAddress"/> resolves, and only while an
/// API is up. Starting and stopping the API is how a test makes it unreachable or brings it back.
/// </summary>
internal sealed class ApiNetwork : HttpMessageHandler
{
    public static readonly Uri ApiAddress = new("http://happymeal-api:8080");

    private volatile HttpMessageInvoker? _api;

    public void Connect(TestServer api)
    {
        _api = new HttpMessageInvoker(api.CreateHandler());
    }

    public void Disconnect()
    {
        _api = null;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var api = _api;
        if (api is null || request.RequestUri!.GetLeftPart(UriPartial.Authority) != ApiAddress.GetLeftPart(UriPartial.Authority))
        {
            throw new HttpRequestException($"Nothing listens at '{request.RequestUri}'.");
        }

        return api.SendAsync(request, cancellationToken);
    }
}
