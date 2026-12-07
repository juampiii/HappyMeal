using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.Application.Features.Recipes;
using Happymeal.Contracts;
using Happymeal.Domain.Params;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging;
using Happymeal.Messaging.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using InfrastructureExtensions = Happymeal.Infrastructure.Configuration.ServiceExtensions;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class RecipePublishingTests(RecipePublishingFixture fixture)
    : TestBase(fixture.Api), IClassFixture<RecipePublishingFixture>
{
    private const string RecipesRoute = "api/recipes";
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    // Every test consumes as a service of its own, so it has its own queues.
    private readonly string _service = $"tests-{Guid.NewGuid():N}";
    private readonly ReceivedRecipes _received = new();

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Consumer_WhenARecipeIsCreatedChangedPublishedAndHidden_ShouldReceiveEveryState()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var recipeId = Guid.CreateVersion7();
        var createRequest = new CreateRecipeRequestDto(
            recipeId,
            "Burger",
            "Not sent",
            Ingredients: [new IngredientParams("Beef", 150.5m, "g", "minced"), new IngredientParams("Salt", null, null)],
            Steps: ["Not sent"],
            Servings: 2,
            Tags: ["dinner"]);

        // Act
        await CreateAsync(createRequest);
        var created = await WaitForMessageAsync(recipeId, version: 1);
        var updateResponse = await Client.PutAsJsonAsync(
            $"{RecipesRoute}/{recipeId}",
            new UpdateRecipeRequestDto(
                "Burger XL",
                Ingredients: [new IngredientParams("Beef", 200m, "g")],
                Steps: ["Cook"]),
            CancellationToken);
        var updated = await WaitForMessageAsync(recipeId, version: 2);
        var publishResponse = await Client.PostAsync($"{RecipesRoute}/{recipeId}/publish", null, CancellationToken);
        var published = await WaitForMessageAsync(recipeId, version: 3);
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{recipeId}", CancellationToken);
        var hidden = await WaitForMessageAsync(recipeId, version: 4);

        // Assert
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        created.Body.Should().BeEquivalentTo(
            new RecipeChangedIntegrationEvent(
                recipeId,
                Domain.Household.DefaultId,
                Version: 1,
                RecipeChangedStatus.Draft,
                "Burger",
                Servings: 2,
                Tags: ["dinner"],
                Ingredients:
                [
                    new RecipeChangedIngredient(0, "Beef", 150.5m, "g", "minced"),
                    new RecipeChangedIngredient(1, "Salt", null, null, null)
                ]),
            options => options.WithStrictOrdering());
        updated.Body.Name.Should().Be("Burger XL");
        updated.Body.Status.Should().Be(RecipeChangedStatus.Draft);
        updated.Body.Servings.Should().BeNull();
        updated.Body.Tags.Should().BeEmpty();
        published.Body.Status.Should().Be(RecipeChangedStatus.Published);
        hidden.Body.Status.Should().Be(RecipeChangedStatus.Hidden);

        var outbox = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        outbox.Should().OnlyContain(m => m.Attempts == 0 && m.Error == null && m.DeadLetteredOn == null);
        outbox.Should().HaveCount(4);
        outbox.Select(m => m.CorrelationId).Should().OnlyHaveUniqueItems("each request has its own");
        AssertIdentity(created, outbox);
        AssertIdentity(updated, outbox);
        AssertIdentity(published, outbox);
        AssertIdentity(hidden, outbox);
        created.SchemaVersion.Should().Be(1);
        created.Type.Should().Be("recipe.changed");
        await consumer.StopAsync(CancellationToken);
    }

    [Fact]
    public async Task Consumer_WhenTheBrokerWasStoppedDuringTheChanges_ShouldReceiveAllOfThemAfterItStarts()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var firstId = Guid.CreateVersion7();
        var secondId = Guid.CreateVersion7();
        await fixture.RabbitMq.Container.StopAsync(CancellationToken);

        // Act
        await CreateAsync(new CreateRecipeRequestDto(firstId, "Burger"));
        await CreateAsync(new CreateRecipeRequestDto(secondId, "Salad"));
        var updateResponse = await Client.PutAsJsonAsync(
            $"{RecipesRoute}/{firstId}",
            new UpdateRecipeRequestDto("Burger XL", Ingredients: [new IngredientParams("Beef", 200m, "g")], Steps: ["Cook"]),
            CancellationToken);
        var publishResponse = await Client.PostAsync($"{RecipesRoute}/{firstId}/publish", null, CancellationToken);
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{secondId}", CancellationToken);
        var readResponse = await Client.GetAsync($"{RecipesRoute}/{firstId}", CancellationToken);
        var healthResponse = await Client.GetAsync("health", CancellationToken);

        // The outage itself is what is tested: it lasts for more claims than the attempts allowed.
        await Task.Delay(
            RecipePublishingFixture.ClaimTimeout * (RecipePublishingFixture.MaxAttempts + 0.5),
            CancellationToken);
        var duringOutage = await GetOutboxAsync();

        // Assert
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        duringOutage.Should().HaveCount(5);
        duringOutage.Should().OnlyContain(m => m.Attempts == 0 && m.ProcessedOn == null && m.DeadLetteredOn == null);
        duringOutage.Should().Contain(m => m.Error != null);

        // Act
        await fixture.RabbitMq.Container.StartAsync(CancellationToken);
        var outboxIds = duringOutage.Select(m => m.Id).ToHashSet();
        await WaitUntilAsync(
            () => Task.FromResult(outboxIds.IsSubsetOf(_received.Messages.Select(m => m.MessageId))),
            "every change to arrive");

        // Assert
        // Each message carries the recipe as it was at its change, not as it is now.
        var first = _received.Messages.Where(m => m.Body.RecipeId == firstId).ToList();
        first.Select(m => (m.Body.Version, m.Body.Name, m.Body.Status)).Should().BeEquivalentTo(
        [
            (1, "Burger", RecipeChangedStatus.Draft),
            (2, "Burger XL", RecipeChangedStatus.Draft),
            (3, "Burger XL", RecipeChangedStatus.Published)
        ]);
        var second = _received.Messages.Where(m => m.Body.RecipeId == secondId).ToList();
        second.Select(m => (m.Body.Version, m.Body.Status)).Should().BeEquivalentTo(
        [
            (1, RecipeChangedStatus.Draft),
            (2, RecipeChangedStatus.Hidden)
        ]);
        var outbox = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        outbox.Should().OnlyContain(m => m.Attempts == 0 && m.ProcessedOn != null && m.DeadLetteredOn == null);
        await consumer.StopAsync(CancellationToken);
    }

    [Fact]
    public async Task ResendCommand_WhenRecipesExistedBeforeTheConsumer_ShouldDeliverEachOneAndChangeNothingElse()
    {
        // Arrange
        var draftId = Guid.CreateVersion7();
        var publishedId = Guid.CreateVersion7();
        var hiddenId = Guid.CreateVersion7();
        await CreateAsync(new CreateRecipeRequestDto(draftId, "Burger"));
        await CreateAsync(new CreateRecipeRequestDto(
            publishedId,
            "Salad",
            Ingredients: [new IngredientParams("Lettuce", 1m, null)],
            Steps: ["Wash"]));
        await CreateAsync(new CreateRecipeRequestDto(hiddenId, "Soup"));
        var publishResponse = await Client.PostAsync($"{RecipesRoute}/{publishedId}/publish", null, CancellationToken);
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{hiddenId}", CancellationToken);
        var before = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        var recipesBefore = await GetRecipeRowsAsync();
        using var consumer = await StartConsumerAsync();

        // Act
        var firstRun = await RunResendCommandAsync();
        await WaitUntilAsync(() => Task.FromResult(_received.Messages.Count >= 3), "the first resend");
        var afterFirstRun = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        var first = _received.Messages.ToList();

        // Assert
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        firstRun.ExitCode.Should().Be(0, firstRun.Output);
        firstRun.Output.Should().Contain("Queued 3 recipe(s)")
            .And.NotContain("Now listening on")
            .And.NotContain("Application started");
        first.Select(m => (m.Body.RecipeId, m.Body.Version, m.Body.Status)).Should().BeEquivalentTo(
        [
            (draftId, 1, RecipeChangedStatus.Draft),
            (publishedId, 2, RecipeChangedStatus.Published),
            (hiddenId, 2, RecipeChangedStatus.Hidden)
        ]);
        var queued = afterFirstRun.ExceptBy(before.Select(m => m.Id), m => m.Id).ToList();
        queued.Should().OnlyContain(m => m.Attempts == 0 && m.Error == null && m.DeadLetteredOn == null);
        first.Select(m => m.MessageId).Should().BeEquivalentTo(queued.Select(m => m.Id));
        var firstRunId = queued.Select(m => m.CorrelationId).Distinct().Should().ContainSingle().Subject;
        first.Should().OnlyContain(m => m.CorrelationId == firstRunId);
        before.Select(m => m.CorrelationId).Should().NotContain(firstRunId);
        // As the console shows it with the settings of the API.
        firstRun.Output.Should().Contain($"CorrelationId:{firstRunId}");

        // Act
        var secondRun = await RunResendCommandAsync();
        await WaitUntilAsync(() => Task.FromResult(_received.Messages.Count >= 6), "the second resend");
        await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        var second = _received.Messages.Skip(first.Count).ToList();

        // Assert
        secondRun.ExitCode.Should().Be(0, secondRun.Output);
        second.Select(m => m.Body).Should().BeEquivalentTo(first.Select(m => m.Body));
        var secondRunId = second.Select(m => m.CorrelationId).Distinct().Should().ContainSingle().Subject;
        secondRunId.Should().NotBe(firstRunId);
        var recipesAfter = await GetRecipeRowsAsync();
        recipesAfter.Should().BeEquivalentTo(recipesBefore);
        await consumer.StopAsync(CancellationToken);
    }

    private static void AssertIdentity(
        IncomingMessage<RecipeChangedIntegrationEvent> message,
        IReadOnlyList<OutboxMessage> outbox)
    {
        var stored = outbox.Single(m => m.Id == message.MessageId);
        message.CorrelationId.Should().Be(stored.CorrelationId);
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!await condition())
        {
            elapsed.Elapsed.Should().BeLessThan(Timeout, $"waiting for {description}");
            await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken);
        }
    }

    private async Task CreateAsync(CreateRecipeRequestDto request)
    {
        var response = await Client.PostAsJsonAsync(RecipesRoute, request, CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    /// <summary>The change counter of every recipe and the row version, which any write to the row changes.</summary>
    private Task<List<(Guid Id, int ChangeCounter, uint Revision)>> GetRecipeRowsAsync()
    {
        return QueryAsync(async db => (await db.Recipes
                .Select(r => new { r.Id, r.ChangeCounter, r.Revision })
                .ToListAsync(CancellationToken))
            .Select(r => (r.Id, r.ChangeCounter, r.Revision))
            .ToList());
    }

    /// <summary>Runs the API as the image does, in a process of its own, against the same database.</summary>
    private async Task<(int ExitCode, string Output)> RunResendCommandAsync()
    {
        var connectionString = Factory.Services.GetRequiredService<IConfiguration>()
            .GetConnectionString(InfrastructureExtensions.ConnectionStringName);
        var startInfo = new ProcessStartInfo("dotnet", ["Happymeal.API.dll", "resend-recipes"])
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        startInfo.Environment[$"ConnectionStrings__{InfrastructureExtensions.ConnectionStringName}"] = connectionString;

        using var process = Process.Start(startInfo)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);

            return (process.ExitCode, await output + await error);
        }
        finally
        {
            // A command that started the server would never end on its own.
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private Task<List<OutboxMessage>> GetOutboxAsync()
    {
        return QueryAsync(db => db.OutboxMessages.ToListAsync(CancellationToken));
    }

    private async Task<List<OutboxMessage>> WaitForOutboxAsync(Func<List<OutboxMessage>, bool> isDone)
    {
        List<OutboxMessage> messages = [];
        await WaitUntilAsync(
            async () =>
            {
                messages = await GetOutboxAsync();
                return isDone(messages);
            },
            "the outbox");

        return messages;
    }

    private async Task<IncomingMessage<RecipeChangedIntegrationEvent>> WaitForMessageAsync(
        Guid recipeId,
        int version)
    {
        await WaitUntilAsync(
            () => Task.FromResult(_received.Messages.Any(m => m.Body.RecipeId == recipeId && m.Body.Version == version)),
            $"version {version} of recipe {recipeId}");

        return _received.Messages.First(m => m.Body.RecipeId == recipeId && m.Body.Version == version);
    }

    /// <summary>Starts a service that consumes recipe changes, and waits until its queue exists and is consumed.</summary>
    private async Task<IHost> StartConsumerAsync()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(fixture.RabbitMq.CreateSettings());
        builder.Services.AddSingleton(_received);
        builder.Services.AddDbContext<ConsumerDbContext>(options =>
            options.UseNpgsql(fixture.ConsumerDatabase.ConnectionString));
        builder.Services.AddMessageConsumer<ConsumerDbContext, RecipeChangedIntegrationEvent, RecipeChangedRecorder>(
            builder.Configuration,
            _service);

        var host = builder.Build();
        await host.StartAsync(CancellationToken);

        var queue = MessagingTopology.ConsumerQueue(_service, RecipeChangedIntegrationEvent.MessageType);
        await using var connection = await fixture.RabbitMq.ConnectAsync();
        await WaitUntilAsync(
            async () =>
            {
                // A channel is closed by the broker when the queue does not exist yet.
                await using var channel = await connection.CreateChannelAsync(cancellationToken: CancellationToken);
                try
                {
                    return (await channel.QueueDeclarePassiveAsync(queue, CancellationToken)).ConsumerCount == 1;
                }
                catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
                {
                    return false;
                }
            },
            $"a consumer of {queue}");

        return host;
    }

    private sealed class ReceivedRecipes
    {
        public ConcurrentQueue<IncomingMessage<RecipeChangedIntegrationEvent>> Messages { get; } = new();
    }

    private sealed class RecipeChangedRecorder(ReceivedRecipes received) : IMessageHandler<RecipeChangedIntegrationEvent>
    {
        public Task HandleAsync(
            IncomingMessage<RecipeChangedIntegrationEvent> message,
            CancellationToken cancellationToken)
        {
            received.Messages.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
