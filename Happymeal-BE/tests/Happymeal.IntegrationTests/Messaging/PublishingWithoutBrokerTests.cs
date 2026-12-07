using Happymeal.Messaging;
using Happymeal.Messaging.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class PublishingWithoutBrokerTests
{
    [Theory]
    [InlineData(null)]
    // Nothing listens on port 1.
    [InlineData("127.0.0.1")]
    public async Task PublishAsync_WhenBrokerIsDownOrNotConfigured_ShouldStartTheHostAndFailAsTemporary(string? host)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Messaging:Host"] = host,
            ["Messaging:Port"] = "1"
        });
        builder.Services.AddMessagePublisher(builder.Configuration);
        using var application = builder.Build();
        var message = new OutgoingMessage(
            MessageId: Guid.CreateVersion7(),
            Type: "recipe.changed",
            SchemaVersion: 1,
            CorrelationId: Guid.NewGuid(),
            Body: new { });

        // Act
        await application.StartAsync(cancellationToken);
        var publisher = application.Services.GetRequiredService<IMessagePublisher>();
        var result = await publisher.PublishAsync(message, cancellationToken);
        await application.StopAsync(cancellationToken);

        // Assert
        result.Status.Should().Be(PublishStatus.TemporaryFailure);
    }
}
