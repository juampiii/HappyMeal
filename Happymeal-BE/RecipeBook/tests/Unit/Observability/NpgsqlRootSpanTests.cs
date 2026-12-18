using System.Diagnostics;
using Happymeal.Messaging;
using Happymeal.Observability;

namespace Happymeal.UnitTests.Observability;

[Collection(ObservabilityCollection.Name)]
public class NpgsqlRootSpanTests
{
    private const string NpgsqlSourceName = "Npgsql";

    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["OTEL_TRACES_SAMPLER"] = "parentbased_traceidratio",
        ["OTEL_TRACES_SAMPLER_ARG"] = "1.0"
    };

    [Fact]
    public async Task Span_WhenNpgsqlStartsItWithoutAParent_ShouldNotBeExported()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings);
        using var npgsql = new ActivitySource(NpgsqlSourceName);
        using var messaging = new ActivitySource(MessagingTelemetry.SourceName);
        Activity.Current = null;

        // Act
        using (var command = npgsql.StartActivity("SELECT outbox", ActivityKind.Client))
        {
            command.Should().NotBeNull("the sampler records it; the drop happens when it ends");
        }

        messaging.StartActivity("sentinel publish")?.Dispose();

        // Assert
        var names = host.Spans.Spans.Select(span => span.DisplayName).ToList();
        names.Should().Contain("sentinel publish");
        names.Should().NotContain("SELECT outbox");
    }

    [Fact]
    public async Task Span_WhenNpgsqlStartsItInsideAnotherSpan_ShouldBeExportedInTheSameTrace()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings);
        using var npgsql = new ActivitySource(NpgsqlSourceName);
        using var messaging = new ActivitySource(MessagingTelemetry.SourceName);
        Activity.Current = null;

        // Act
        ActivityTraceId traceId;
        using (var handling = messaging.StartActivity("recipe.published process", ActivityKind.Consumer))
        {
            traceId = handling!.TraceId;
            npgsql.StartActivity("INSERT inbox", ActivityKind.Client)?.Dispose();
        }

        // Assert
        var database = host.Spans.Spans.Should().ContainSingle(span => span.DisplayName == "INSERT inbox").Subject;
        database.TraceId.Should().Be(traceId);
        database.ParentSpanId.Should().NotBe(default(ActivitySpanId));
    }

    [Fact]
    public async Task Span_WhenNpgsqlStartsItUnderARemoteParent_ShouldBeExported()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings);
        using var npgsql = new ActivitySource(NpgsqlSourceName);
        var remote = new ActivityContext(
            ActivityTraceId.CreateRandom(),
            ActivitySpanId.CreateRandom(),
            ActivityTraceFlags.Recorded,
            isRemote: true);
        Activity.Current = null;

        // Act
        npgsql.StartActivity("SELECT remote", ActivityKind.Client, remote)?.Dispose();

        // Assert
        host.Spans.Spans.Should().ContainSingle(span => span.DisplayName == "SELECT remote")
            .Which.TraceId.Should().Be(remote.TraceId);
    }

    [Fact]
    public async Task Span_WhenTheMessagingLibraryStartsItWithoutAParent_ShouldStillBeExported()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(Settings);
        using var messaging = new ActivitySource(MessagingTelemetry.SourceName);
        Activity.Current = null;

        // Act
        messaging.StartActivity("recipe.published publish", ActivityKind.Producer)?.Dispose();
        messaging.StartActivity("recipe.published process", ActivityKind.Consumer)?.Dispose();

        // Assert
        host.Spans.Spans.Select(span => span.DisplayName).Should()
            .Contain(["recipe.published publish", "recipe.published process"]);
    }

    [Fact]
    public async Task Span_WhenNpgsqlStartsItWithoutAParentAndTheRatioIsZero_ShouldNotBeExportedAndOthersFollowTheSampler()
    {
        // Arrange
        var settings = new Dictionary<string, string?>(Settings) { ["OTEL_TRACES_SAMPLER_ARG"] = "0" };
        await using var host = await ObservabilityTestHost.StartAsync(settings);
        using var npgsql = new ActivitySource(NpgsqlSourceName);
        using var messaging = new ActivitySource(MessagingTelemetry.SourceName);
        Activity.Current = null;

        // Act
        npgsql.StartActivity("SELECT outbox", ActivityKind.Client)?.Dispose();
        messaging.StartActivity("recipe.published publish", ActivityKind.Producer)?.Dispose();

        // Assert
        host.Spans.Spans.Should().BeEmpty("the sampler of the configuration still decides for every source");
    }
}
