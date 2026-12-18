using System.Diagnostics;
using Happymeal.Messaging;
using Happymeal.Observability;

namespace Happymeal.UnitTests.Observability;

[Collection(ObservabilityCollection.Name)]
public class MessagingSourceTests
{
    [Fact]
    public void MessagingSourceName_ShouldBeTheNameOfTheSourceOfTheMessagingLibrary() =>
        ObservabilityExtensions.MessagingSourceName.Should().Be(MessagingTelemetry.SourceName);

    [Fact]
    public async Task Setup_WhenTheMessagingLibraryStartsASpan_ShouldExportIt()
    {
        // Arrange
        await using var host = await ObservabilityTestHost.StartAsync(new Dictionary<string, string?>());
        using var source = new ActivitySource(MessagingTelemetry.SourceName);

        // Act
        source.StartActivity("recipe.published publish")?.Dispose();

        // Assert
        host.Spans.Spans.Should().ContainSingle(span => span.DisplayName == "recipe.published publish");
    }
}
