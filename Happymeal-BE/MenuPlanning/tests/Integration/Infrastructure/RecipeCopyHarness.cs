using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Contracts;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.Messaging.Inbox;
using Happymeal.Messaging.Publishing;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

public sealed record RecipeItem(Guid Id, string Name, int? Servings);

public sealed record RecipeList(IReadOnlyList<RecipeItem> Items);

/// <summary>
/// The service with its consumers against a real broker and database, and the means to feed it messages as the recipe
/// book would. Every instance has a household of its own, so tests that share a database do not see each other.
/// </summary>
internal sealed class RecipeCopyHarness(RabbitMqFixture rabbitMq, MenuPlanningDatabaseFixture database)
    : IAsyncDisposable
{
    public const string PublishedQueue = "menuplanning.recipe-published";
    public const string HiddenQueue = "menuplanning.recipe-hidden";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private readonly ApiNetwork _network = new();
    private readonly FakeApi _api = new();
    private MenuPlanningService _service = null!;

    public Guid HouseholdId { get; } = Guid.CreateVersion7();

    public async Task StartAsync()
    {
        await database.MigrateAsync();
        await _api.StartAsync(_network);

        var settings = rabbitMq.CreateSettings();
        settings["Messaging:RetryBaseDelay"] = TimeSpan.FromMilliseconds(50).ToString();
        _service = new MenuPlanningService(database.ConnectionString, _network, settings);
        // Creating the client starts the host and, with it, the consumers.
        using var client = _service.CreateClient();

        await WaitUntilAsync(async () => await ConsumerCountAsync(PublishedQueue) == 1, $"a consumer of {PublishedQueue}");
        await WaitUntilAsync(async () => await ConsumerCountAsync(HiddenQueue) == 1, $"a consumer of {HiddenQueue}");
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        await _api.DisposeAsync();
    }

    public async Task<Guid> PublishAsync(
        Guid recipeId,
        int version,
        string name,
        int? servings = 2,
        Guid? householdId = null,
        Guid? messageId = null)
    {
        var body = new RecipePublishedIntegrationEvent(
            recipeId,
            householdId ?? HouseholdId,
            version,
            name,
            servings,
            Tags: [],
            Ingredients: []);

        return await SendAsync(body, messageId);
    }

    public async Task<Guid> HideAsync(
        Guid recipeId,
        int version,
        Guid? householdId = null,
        Guid? messageId = null)
    {
        return await SendAsync(
            new RecipeHiddenIntegrationEvent(recipeId, householdId ?? HouseholdId, version),
            messageId);
    }

    /// <summary>Waits until the consumers have committed these messages, which the inbox records.</summary>
    public async Task WaitUntilProcessedAsync(params Guid[] messageIds)
    {
        foreach (var messageId in messageIds)
        {
            await WaitUntilAsync(
                async () =>
                {
                    await using var context = CreateContext();
                    return await context.Set<InboxMessage>().AnyAsync(
                        inbox => inbox.MessageId == messageId,
                        TestContext.Current.CancellationToken);
                },
                $"message {messageId} to be processed");
        }
    }

    public async Task<int> CountInboxEntriesAsync(Guid messageId)
    {
        await using var context = CreateContext();

        return await context.Set<InboxMessage>().CountAsync(
            inbox => inbox.MessageId == messageId,
            TestContext.Current.CancellationToken);
    }

    /// <summary>The stored copy, whether or not it is available.</summary>
    public async Task<Recipe?> FindAsync(Guid recipeId)
    {
        await using var context = CreateContext();

        return await context.Recipes.SingleOrDefaultAsync(
            recipe => recipe.Id == recipeId,
            TestContext.Current.CancellationToken);
    }

    public async Task<int> CountCopiesAsync(Guid recipeId)
    {
        await using var context = CreateContext();

        return await context.Recipes.CountAsync(
            recipe => recipe.Id == recipeId,
            TestContext.Current.CancellationToken);
    }

    /// <summary>Asks for the recipes with the session of this harness's household, or of another one.</summary>
    public async Task<HttpResponseMessage> GetRecipesResponseAsync(string? name = null, Guid? householdId = null)
    {
        using var client = _service.CreateClient();
        var token = _api.CreateToken(householdId: householdId ?? HouseholdId);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            name is null ? "/api/menus/recipes" : $"/api/menus/recipes?name={Uri.EscapeDataString(name)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<IReadOnlyList<RecipeItem>> GetRecipesAsync(string? name = null, Guid? householdId = null)
    {
        using var response = await GetRecipesResponseAsync(name, householdId);
        response.EnsureSuccessStatusCode();
        var list = await response.Content.ReadFromJsonAsync<RecipeList>(
            System.Text.Json.JsonSerializerOptions.Web,
            TestContext.Current.CancellationToken);

        return list!.Items;
    }

    public async Task<HttpResponseMessage> GetRecipesWithoutSessionAsync()
    {
        using var client = _service.CreateClient();

        return await client.GetAsync("/api/menus/recipes", TestContext.Current.CancellationToken);
    }

    public async Task<uint> MessagesWaitingAsync(string queue)
    {
        return (await FindQueueAsync(queue))?.MessageCount ?? 0;
    }

    public async Task<bool> QueueExistsAsync(string queue)
    {
        return await FindQueueAsync(queue) is not null;
    }

    public static async Task WaitUntilAsync(Func<Task<bool>> condition, string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!await condition())
        {
            elapsed.Elapsed.Should().BeLessThan(Timeout, $"waiting for {description}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }
    }

    private MenuPlanningDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>().UseNpgsql(database.ConnectionString).Options;

        return new MenuPlanningDbContext(options);
    }

    private async Task<Guid> SendAsync<TEvent>(TEvent body, Guid? messageId)
        where TEvent : IIntegrationEvent
    {
        var message = new OutgoingMessage<TEvent>(messageId ?? Guid.CreateVersion7(), Guid.NewGuid(), body);
        await using var services = rabbitMq.CreateServices();
        var publisher = services.GetRequiredService<IMessagePublisher>();

        // A broker that just started may not accept publishes yet.
        await WaitUntilAsync(
            async () => (await publisher.PublishAsync(message, TestContext.Current.CancellationToken)).Status
                == PublishStatus.Published,
            "the message to be published");

        return message.MessageId;
    }

    private async Task<uint?> ConsumerCountAsync(string queue)
    {
        return (await FindQueueAsync(queue))?.ConsumerCount;
    }

    private async Task<QueueDeclareOk?> FindQueueAsync(string queue)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await rabbitMq.ConnectAsync();
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        try
        {
            return await channel.QueueDeclarePassiveAsync(queue, cancellationToken);
        }
        catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
        {
            // The queue does not exist yet.
            return null;
        }
    }
}
