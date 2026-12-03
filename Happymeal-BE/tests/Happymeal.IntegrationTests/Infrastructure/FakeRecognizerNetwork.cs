using System.Net;
using System.Text;

namespace Happymeal.IntegrationTests.Infrastructure;

/// <summary>
/// Stands in for the recognizer service behind the real Refit client. Until a test says otherwise it behaves
/// as a stopped service, so the rest of the suite runs without a recognizer.
/// </summary>
public sealed class FakeRecognizerNetwork : HttpMessageHandler
{
    private Func<CancellationToken, Task<HttpResponseMessage>> _respond = Stopped;

    /// <summary>The bodies received since the last <see cref="Stop"/>.</summary>
    public List<string> ReceivedBodies { get; } = [];

    public void Stop()
    {
        ReceivedBodies.Clear();
        _respond = Stopped;
    }

    public void Answer(
        string body,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        _respond = _ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });
    }

    public void Hang()
    {
        _respond = async cancellationToken =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ReceivedBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
        var response = await _respond(cancellationToken);
        response.RequestMessage = request;
        return response;
    }

    private static Task<HttpResponseMessage> Stopped(CancellationToken cancellationToken)
    {
        return Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused."));
    }
}
