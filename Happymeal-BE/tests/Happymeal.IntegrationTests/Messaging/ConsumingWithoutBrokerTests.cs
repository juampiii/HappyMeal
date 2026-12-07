using Happymeal.Messaging.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class ConsumingWithoutBrokerTests
{
    [Theory]
    [InlineData(null)]
    // Nothing listens on port 1.
    [InlineData("127.0.0.1")]
    public async Task Host_WhenBrokerIsDownOrNotConfigured_ShouldStartAndStopWithAConsumer(string? host)
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Messaging:Host"] = host,
            ["Messaging:Port"] = "1"
        });
        builder.Services.AddDbContext<ConsumerDbContext>(options => options.UseNpgsql());
        builder.Services.AddSingleton<Probe>();
        builder.Services.AddMessageConsumer<ConsumerDbContext, ProbeBody, ProbeHandler>(
            builder.Configuration,
            service: "tests",
            messageType: "recipe.changed");
        using var application = builder.Build();
        var lifetime = application.Services.GetRequiredService<IHostApplicationLifetime>();

        // Act
        await application.StartAsync(cancellationToken);
        // Long enough for the first connection to be refused.
        await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        var stoppingByItself = lifetime.ApplicationStopping.IsCancellationRequested;
        var stop = () => application.StopAsync(cancellationToken);

        // Assert
        stoppingByItself.Should().BeFalse();
        await stop.Should().NotThrowAsync();
    }
}
