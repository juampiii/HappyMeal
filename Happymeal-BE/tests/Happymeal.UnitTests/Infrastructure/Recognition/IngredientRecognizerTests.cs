using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.Results;
using Happymeal.Infrastructure.Recognition;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Happymeal.UnitTests.Infrastructure.Recognition;

/// <summary>Uses the real registration and Refit client; only the network is replaced.</summary>
public class IngredientRecognizerTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static async Task<Result<IReadOnlyList<RecognizedIngredientDto>>> RecognizeAsync(
        HttpMessageHandler? network,
        string? baseUrl = null,
        CancellationToken? cancellationToken = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new(RecognizerServiceExtensions.BaseUrlKey, baseUrl)])
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIngredientRecognizer(configuration);
        if (network is not null)
        {
            services.AddHttpClient(RecognizerServiceExtensions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => network);
        }

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sut = scope.ServiceProvider.GetRequiredService<IIngredientRecognizer>();

        return await sut.RecognizeAsync("200 g de harina", cancellationToken ?? CancellationToken);
    }

    private static StubNetwork Answering(
        string body,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        return new StubNetwork((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        }));
    }

    private static void AssertUnavailable(Result<IReadOnlyList<RecognizedIngredientDto>> result)
    {
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Unavailable);
        result.Error.Code.Should().Be(RecognitionErrorCodes.Unavailable);
    }

    [Fact]
    public async Task RecognizeAsync_WhenAnswerFollowsTheContract_ShouldReturnTheLines()
    {
        // Arrange
        Uri? requestUri = null;
        string? requestBody = null;
        var network = new StubNetwork(async (request, cancellationToken) =>
        {
            requestUri = request.RequestUri;
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {"lines":[
                      {"text":"200 g de harina","quantity":200.0,"unit":"g","name":"harina","remark":null,"mark":null},
                      {"text":"???","quantity":null,"unit":null,"name":null,"remark":null,"mark":"notUnderstood"}
                    ]}
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        });

        // Act
        var result = await RecognizeAsync(network);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new RecognizedIngredientDto("200 g de harina", 200m, "g", "harina", null, null),
            new RecognizedIngredientDto("???", null, null, null, null, "notUnderstood"));
        requestUri.Should().Be(new Uri("http://recognizer:8080/recognize"));
        requestBody.Should().Be("""{"text":"200 g de harina"}""");
    }

    [Theory]
    [InlineData("g", "range")]
    [InlineData("kg", "vagueAmount")]
    [InlineData("ml", "unknownUnit")]
    [InlineData("l", "notUnderstood")]
    [InlineData("ud", "tooLong")]
    [InlineData("cucharadita", null)]
    [InlineData("cucharada", null)]
    [InlineData("diente", null)]
    [InlineData("lata", null)]
    public async Task RecognizeAsync_WhenCodesAreInTheContract_ShouldAcceptThem(
        string unit,
        string? mark)
    {
        // Arrange
        var markJson = mark is null ? "null" : $"\"{mark}\"";
        var network = Answering($$"""{"lines":[{"text":"a","unit":"{{unit}}","mark":{{markJson}}}]}""");

        // Act
        var result = await RecognizeAsync(network);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"lines":null}""")]
    [InlineData("""{"lines":[null]}""")]
    [InlineData("""{"lines":[{"quantity":1}]}""")]
    [InlineData("""{"lines":[{"text":"a","unit":"ramita"}]}""")]
    [InlineData("""{"lines":[{"text":"a","unit":"G"}]}""")]
    [InlineData("""{"lines":[{"text":"a","mark":"doubtful"}]}""")]
    [InlineData("""{"lines":[{"text":"a","quantity":0}]}""")]
    [InlineData("""{"lines":[{"text":"a","quantity":-1.5}]}""")]
    [InlineData("""{"lines":[{"text":"a","quantity":"2"}]}""")]
    [InlineData("""{"lines":[{"text":"a","quantity":1e400}]}""")]
    public async Task RecognizeAsync_WhenAnswerIsInvalid_ShouldFailAsUnavailable(string body)
    {
        // Act
        var result = await RecognizeAsync(Answering(body));

        // Assert
        AssertUnavailable(result);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task RecognizeAsync_WhenStatusIsNotOk_ShouldFailAsUnavailableWithoutRetrying(HttpStatusCode status)
    {
        // Arrange
        var calls = 0;
        var network = new StubNetwork((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent("""{"lines":[]}""", Encoding.UTF8, "application/json")
            });
        });

        // Act
        var result = await RecognizeAsync(network);

        // Assert
        AssertUnavailable(result);
        calls.Should().Be(1);
    }

    [Theory]
    [InlineData(null, "http://recognizer:8080/recognize")]
    [InlineData("", "http://recognizer:8080/recognize")]
    [InlineData("   ", "http://recognizer:8080/recognize")]
    [InlineData("http://localhost:8092", "http://localhost:8092/recognize")]
    [InlineData("https://recognizer.test", "https://recognizer.test/recognize")]
    public async Task RecognizeAsync_WhenBaseUrlIsBlankOrValid_ShouldCallThatAddress(
        string? baseUrl,
        string expectedUri)
    {
        // Arrange
        Uri? requestUri = null;
        var network = new StubNetwork((request, _) =>
        {
            requestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"lines":[]}""", Encoding.UTF8, "application/json")
            });
        });

        // Act
        var result = await RecognizeAsync(network, baseUrl);

        // Assert
        result.IsSuccess.Should().BeTrue();
        requestUri.Should().Be(new Uri(expectedUri));
    }

    [Theory]
    [InlineData("recognizer")]
    [InlineData("recognizer:8080")]
    [InlineData("/recognizer")]
    [InlineData("http://")]
    [InlineData("ftp://recognizer")]
    public async Task RecognizeAsync_WhenBaseUrlIsNotAnHttpAddress_ShouldFailAsUnavailableWithoutCalling(string baseUrl)
    {
        // Arrange
        var calls = 0;
        var network = new StubNetwork((_, _) =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        // Act
        var result = await RecognizeAsync(network, baseUrl);

        // Assert
        AssertUnavailable(result);
        calls.Should().Be(0);
    }

    [Fact]
    public async Task RecognizeAsync_WhenNothingListens_ShouldFailAsUnavailable()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        // Act
        var result = await RecognizeAsync(network: null, baseUrl: $"http://127.0.0.1:{port}");

        // Assert
        AssertUnavailable(result);
    }

    [Fact]
    public async Task RecognizeAsync_WhenNoAnswerArrivesInTime_ShouldFailAsUnavailable()
    {
        // Arrange
        var network = new StubNetwork(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        });

        // Act
        var result = await RecognizeAsync(network);

        // Assert
        AssertUnavailable(result);
    }

    [Fact]
    public async Task RecognizeAsync_WhenTheBodyDoesNotArriveInTime_ShouldFailAsUnavailable()
    {
        // Arrange
        var network = new StubNetwork((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StalledStream())
        }));

        // Act
        var result = await RecognizeAsync(network);

        // Assert
        AssertUnavailable(result);
    }

    [Fact]
    public async Task RecognizeAsync_WhenTheCallerCancels_ShouldThrow()
    {
        // Arrange
        using var caller = new CancellationTokenSource();
        var network = new StubNetwork(async (_, cancellationToken) =>
        {
            await caller.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Unreachable.");
        });

        // Act
        var act = () => RecognizeAsync(network, cancellationToken: caller.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private sealed class StubNetwork(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var response = await respond(request, cancellationToken);
            // The real handlers set it, and Refit relies on it.
            response.RequestMessage = request;
            return response;
        }
    }

    /// <summary>A response body that never sends anything.</summary>
    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override async Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override Task CopyToAsync(
            Stream destination,
            int bufferSize,
            CancellationToken cancellationToken)
        {
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }
}
