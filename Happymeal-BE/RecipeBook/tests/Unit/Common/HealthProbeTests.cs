using Happymeal.Common.Health;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Happymeal.UnitTests.Common;

/// <summary>Probes a real loopback socket, as the container does.</summary>
public class HealthProbeTests
{
    private static readonly TimeSpan _shortTimeout = TimeSpan.FromMilliseconds(500);

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(new[] { "--health-probe" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "resend-recipes" }, false)]
    [InlineData(new[] { "--health-probe", "extra" }, false)]
    public void IsRequested_ShouldOnlyAcceptTheSingleProbeArgument(
        string[] args,
        bool expected)
    {
        // Act
        var requested = HealthProbe.IsRequested(args);

        // Assert
        requested.Should().Be(expected);
    }

    [Theory]
    [InlineData("200 OK")]
    [InlineData("204 No Content")]
    public async Task RunAsync_WhenHealthAnswersSuccess_ShouldReturnZero(string status)
    {
        // Arrange
        using var listener = StartListener();
        var server = AnswerOnceAsync(listener, status);

        // Act
        var exitCode = await HealthProbe.RunAsync(HealthUri(listener), _shortTimeout);

        // Assert
        exitCode.Should().Be(0);
        var request = await server;
        request.Should().StartWith("GET /health HTTP/1.1");
    }

    [Theory]
    [InlineData("503 Service Unavailable")]
    [InlineData("500 Internal Server Error")]
    [InlineData("404 Not Found")]
    [InlineData("307 Temporary Redirect")]
    public async Task RunAsync_WhenHealthAnswersNonSuccess_ShouldReturnOne(string status)
    {
        // Arrange
        using var listener = StartListener();
        var server = AnswerOnceAsync(listener, status);

        // Act
        var exitCode = await HealthProbe.RunAsync(HealthUri(listener), _shortTimeout);

        // Assert
        exitCode.Should().Be(1);
        await server;
    }

    [Fact]
    public async Task RunAsync_WhenNothingListens_ShouldReturnOne()
    {
        // Arrange
        Uri closedUri;
        using (var listener = StartListener())
        {
            closedUri = HealthUri(listener);
            listener.Stop();
        }

        // Act
        var exitCode = await HealthProbe.RunAsync(closedUri, _shortTimeout);

        // Assert
        exitCode.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_WhenHealthNeverAnswers_ShouldReturnOneAfterTheTimeout()
    {
        // Arrange: the system completes the connection, but nobody ever reads or answers it.
        using var listener = StartListener();

        // Act
        var exitCode = await HealthProbe.RunAsync(HealthUri(listener), _shortTimeout);

        // Assert
        exitCode.Should().Be(1);
    }

    private static TcpListener StartListener()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static Uri HealthUri(TcpListener listener)
    {
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        return new Uri($"http://127.0.0.1:{port}/health");
    }

    /// <summary>Accepts one connection, answers with the status line and returns the request line.</summary>
    private static async Task<string> AnswerOnceAsync(
        TcpListener listener,
        string status)
    {
        using var client = await listener.AcceptTcpClientAsync(CancellationToken);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var requestLine = await reader.ReadLineAsync(CancellationToken) ?? string.Empty;
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync(CancellationToken)))
        {
        }

        var response = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Length: 0\r\nLocation: https://127.0.0.1/health\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(response, CancellationToken);
        return requestLine;
    }
}
