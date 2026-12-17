using System.Diagnostics;
using Happymeal.Observability;

namespace Happymeal.UnitTests.Observability;

public sealed class SensitiveDataProcessorTests : IDisposable
{
    private readonly ActivitySource _source = new("Happymeal.UnitTests.SensitiveData");
    private readonly ActivityListener _listener;
    private readonly SensitiveDataProcessor _sut = new();

    public SensitiveDataProcessorTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == _source.Name,
            Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _source.Dispose();
    }

    private Activity StartActivity() => _source.StartActivity("test")!;

    [Theory]
    [InlineData("url.query")]
    [InlineData("http.query")]
    [InlineData("http.request.header.cookie")]
    [InlineData("http.request.header.authorization")]
    [InlineData("http.response.header.set-cookie")]
    [InlineData("db.query.parameter.email")]
    [InlineData("user_agent.original")]
    [InlineData("http.user_agent")]
    [InlineData("client.address")]
    [InlineData("client.port")]
    [InlineData("network.peer.address")]
    [InlineData("net.peer.ip")]
    [InlineData("net.sock.peer.addr")]
    public void OnEnd_WhenASpanHasASensitiveTag_ShouldRemoveIt(string key)
    {
        // Arrange
        using var activity = StartActivity();
        activity.SetTag(key, "ana@example.com");
        activity.SetTag("http.route", "/recipes/{id}");

        // Act
        _sut.OnEnd(activity);

        // Assert
        activity.TagObjects.Should().NotContain(tag => tag.Key == key);
        activity.GetTagItem("http.route").Should().Be("/recipes/{id}");
    }

    [Theory]
    [InlineData("url.full")]
    [InlineData("url.original")]
    [InlineData("http.url")]
    [InlineData("http.target")]
    public void OnEnd_WhenAUrlHasAQueryOrFragment_ShouldKeepOnlyTheUrlWithoutThem(string key)
    {
        // Arrange
        using var activity = StartActivity();
        activity.SetTag(key, "http://recognizer:8080/recognize?email=ana%40example.com#top");

        // Act
        _sut.OnEnd(activity);

        // Assert
        activity.GetTagItem(key).Should().Be("http://recognizer:8080/recognize");
    }

    [Fact]
    public void OnEnd_WhenASpanHasNoSensitiveTag_ShouldLeaveItAsItWas()
    {
        // Arrange
        using var activity = StartActivity();
        activity.SetTag("http.request.method", "GET");
        activity.SetTag("http.response.status_code", 200);

        // Act
        _sut.OnEnd(activity);

        // Assert
        activity.TagObjects.Should().HaveCount(2);
    }
}
