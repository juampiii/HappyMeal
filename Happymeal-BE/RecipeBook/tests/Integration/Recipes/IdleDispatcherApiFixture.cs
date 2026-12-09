using Happymeal.IntegrationTests.Infrastructure;

namespace Happymeal.IntegrationTests.Recipes;

/// <summary>
/// An API with a database of its own whose outbox dispatcher does not run during the tests, so the stored
/// messages stay as the change that queued them wrote them.
/// </summary>
public sealed class IdleDispatcherApiFixture : IAsyncLifetime
{
    public HappymealApiFactory Api { get; } = new()
    {
        // The longest accepted interval. The first poll comes after it.
        Settings = new Dictionary<string, string?> { ["Outbox:PollInterval"] = TimeSpan.FromHours(1).ToString() }
    };

    public ValueTask InitializeAsync()
    {
        return Api.InitializeAsync();
    }

    public ValueTask DisposeAsync()
    {
        return Api.DisposeAsync();
    }
}
