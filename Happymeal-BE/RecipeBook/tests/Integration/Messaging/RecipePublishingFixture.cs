using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Testing;

namespace Happymeal.IntegrationTests.Messaging;

/// <summary>
/// An API with messaging configured, its broker and the database of a consumer. The API has a PostgreSQL of
/// its own, so the dispatcher of the shared API cannot take its outbox messages.
/// </summary>
public sealed class RecipePublishingFixture : IAsyncLifetime
{
    /// <summary>With these outbox settings, a failure that used up attempts would set a message aside in about 10 seconds.</summary>
    public const int MaxAttempts = 2;

    public static readonly TimeSpan ClaimTimeout = TimeSpan.FromSeconds(10);

    public RabbitMqFixture RabbitMq { get; } = new();

    public ConsumerDatabaseFixture ConsumerDatabase { get; } = new();

    public HappymealApiFactory Api { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await RabbitMq.InitializeAsync();
        await ConsumerDatabase.InitializeAsync();

        var settings = RabbitMq.CreateSettings();
        settings["Outbox:PollInterval"] = TimeSpan.FromSeconds(1).ToString();
        settings["Outbox:MaxAttempts"] = MaxAttempts.ToString();
        settings["Outbox:ClaimTimeout"] = ClaimTimeout.ToString();
        Api = new HappymealApiFactory { Settings = settings };
        await Api.InitializeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await Api.DisposeAsync();
        await ConsumerDatabase.DisposeAsync();
        await RabbitMq.DisposeAsync();
    }
}
