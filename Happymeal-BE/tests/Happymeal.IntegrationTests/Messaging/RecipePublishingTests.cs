using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Contracts;
using Happymeal.Domain.Params;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging.Configuration;
using Happymeal.Messaging.Consuming;
using Happymeal.Messaging.Outbox;
using Happymeal.Messaging.RabbitMq;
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
    public async Task Consumer_WhenARecipeIsPublishedAndThenHidden_ShouldReceiveBothMessagesAndNothingAboutDrafts()
    {
        // Arrange
        using var consumer = await StartConsumerAsync();
        var recipeId = Guid.CreateVersion7();
        var draftId = Guid.CreateVersion7();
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
        await CreateAsync(new CreateRecipeRequestDto(draftId, "Salad"));
        var draftHideResponse = await Client.DeleteAsync($"{RecipesRoute}/{draftId}", CancellationToken);
        var publishResponse = await Client.PostAsync($"{RecipesRoute}/{recipeId}/publish", null, CancellationToken);
        await WaitUntilAsync(() => Task.FromResult(!_received.Published.IsEmpty), "the publication");
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{recipeId}", CancellationToken);
        await WaitUntilAsync(() => Task.FromResult(!_received.Hidden.IsEmpty), "the hiding");

        // Assert
        draftHideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var published = _received.Published.Should().ContainSingle().Subject;
        published.Body.Should().BeEquivalentTo(
            new RecipePublishedIntegrationEvent(
                recipeId,
                Domain.Household.DefaultId,
                Version: 2,
                "Burger",
                Servings: 2,
                Tags: ["dinner"],
                Ingredients:
                [
                    new RecipePublishedIngredient(0, "Beef", 150.5m, "g", "minced"),
                    new RecipePublishedIngredient(1, "Salt", null, null, null)
                ]),
            options => options.WithStrictOrdering());
        var hidden = _received.Hidden.Should().ContainSingle().Subject;
        hidden.Body.Should().Be(new RecipeHiddenIntegrationEvent(recipeId, Domain.Household.DefaultId, Version: 3));

        var outbox = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        outbox.Should().OnlyContain(m => m.Attempts == 0 && m.Error == null && m.DeadLetteredOn == null);
        outbox.Should().HaveCount(2);
        outbox.Select(m => m.CorrelationId).Should().OnlyHaveUniqueItems("each request has its own");
        AssertIdentity(published, outbox);
        AssertIdentity(hidden, outbox);
        published.SchemaVersion.Should().Be(1);
        published.Type.Should().Be("recipe.published");
        hidden.SchemaVersion.Should().Be(1);
        hidden.Type.Should().Be("recipe.hidden");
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
        await CreateAsync(CompleteRecipe(firstId, "Burger"));
        await CreateAsync(CompleteRecipe(secondId, "Salad"));
        var firstPublishResponse = await Client.PostAsync($"{RecipesRoute}/{firstId}/publish", null, CancellationToken);
        var secondPublishResponse = await Client.PostAsync($"{RecipesRoute}/{secondId}/publish", null, CancellationToken);
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{secondId}", CancellationToken);
        var readResponse = await Client.GetAsync($"{RecipesRoute}/{firstId}", CancellationToken);
        var healthResponse = await Client.GetAsync("health", CancellationToken);

        // The outage itself is what is tested: it lasts for more claims than the attempts allowed.
        await Task.Delay(
            RecipePublishingFixture.ClaimTimeout * (RecipePublishingFixture.MaxAttempts + 0.5),
            CancellationToken);
        var duringOutage = await GetOutboxAsync();

        // Assert
        firstPublishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        secondPublishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        readResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        duringOutage.Should().HaveCount(3);
        duringOutage.Should().OnlyContain(m => m.Attempts == 0 && m.ProcessedOn == null && m.DeadLetteredOn == null);
        duringOutage.Should().Contain(m => m.Error != null);

        // Act
        await fixture.RabbitMq.Container.StartAsync(CancellationToken);
        var outboxIds = duringOutage.Select(m => m.Id).ToHashSet();
        await WaitUntilAsync(
            () => Task.FromResult(outboxIds.IsSubsetOf(_received.MessageIds)),
            "every change to arrive");

        // Assert
        // Delivery is at least once, so a message may arrive twice.
        _received.Published.Select(m => (m.Body.RecipeId, m.Body.Version, m.Body.Name)).Distinct()
            .Should().BeEquivalentTo(
            [
                (firstId, 2, "Burger"),
                (secondId, 2, "Salad")
            ]);
        _received.Hidden.Select(m => (m.Body.RecipeId, m.Body.Version)).Distinct()
            .Should().BeEquivalentTo([(secondId, 3)]);
        var outbox = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        outbox.Should().OnlyContain(m => m.Attempts == 0 && m.ProcessedOn != null && m.DeadLetteredOn == null);
        await consumer.StopAsync(CancellationToken);
    }

    [Fact]
    public async Task ResendCommand_WhenRecipesExistedBeforeTheConsumer_ShouldDeliverThePublishedOnesAndChangeNothingElse()
    {
        // Arrange
        var draftId = Guid.CreateVersion7();
        var hiddenDraftId = Guid.CreateVersion7();
        var publishedId = Guid.CreateVersion7();
        var hiddenId = Guid.CreateVersion7();
        await CreateAsync(CompleteRecipe(draftId, "Burger"));
        await CreateAsync(CompleteRecipe(hiddenDraftId, "Pizza"));
        await CreateAsync(CompleteRecipe(publishedId, "Salad"));
        await CreateAsync(CompleteRecipe(hiddenId, "Soup"));
        var hideDraftResponse = await Client.DeleteAsync($"{RecipesRoute}/{hiddenDraftId}", CancellationToken);
        var publishResponse = await Client.PostAsync($"{RecipesRoute}/{publishedId}/publish", null, CancellationToken);
        var secondPublishResponse = await Client.PostAsync($"{RecipesRoute}/{hiddenId}/publish", null, CancellationToken);
        var hideResponse = await Client.DeleteAsync($"{RecipesRoute}/{hiddenId}", CancellationToken);
        var before = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        var recipesBefore = await GetRecipeRowsAsync();
        using var consumer = await StartConsumerAsync();

        // Act
        var firstRun = await RunResendCommandAsync();
        await WaitUntilAsync(() => Task.FromResult(_received.MessageIds.Count() >= 2), "the first resend");
        var afterFirstRun = await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));
        var firstPublished = _received.Published.ToList();
        var firstHidden = _received.Hidden.ToList();

        // Assert
        hideDraftResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        secondPublishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        firstRun.ExitCode.Should().Be(0, firstRun.Output);
        firstRun.Output.Should().Contain("Queued 2 recipe(s)")
            .And.NotContain("Now listening on")
            .And.NotContain("Application started");
        var published = firstPublished.Should().ContainSingle().Subject;
        published.Body.RecipeId.Should().Be(publishedId);
        published.Body.Version.Should().Be(2);
        published.Body.Name.Should().Be("Salad");
        published.Body.Ingredients.Should().ContainSingle().Which.Name.Should().Be("Water");
        var hidden = firstHidden.Should().ContainSingle().Subject;
        hidden.Body.Should().Be(new RecipeHiddenIntegrationEvent(hiddenId, Domain.Household.DefaultId, Version: 3));
        var queued = afterFirstRun.ExceptBy(before.Select(m => m.Id), m => m.Id).ToList();
        queued.Should().OnlyContain(m => m.Attempts == 0 && m.Error == null && m.DeadLetteredOn == null);
        _received.MessageIds.Should().BeEquivalentTo(queued.Select(m => m.Id));
        var firstRunId = queued.Select(m => m.CorrelationId).Distinct().Should().ContainSingle().Subject;
        published.CorrelationId.Should().Be(firstRunId);
        hidden.CorrelationId.Should().Be(firstRunId);
        before.Select(m => m.CorrelationId).Should().NotContain(firstRunId);
        // As the console shows it with the settings of the API.
        firstRun.Output.Should().Contain($"CorrelationId:{firstRunId}");

        // Act
        var secondRun = await RunResendCommandAsync();
        await WaitUntilAsync(() => Task.FromResult(_received.MessageIds.Count() >= 4), "the second resend");
        await WaitForOutboxAsync(messages => messages.All(m => m.ProcessedOn is not null));

        // Assert
        secondRun.ExitCode.Should().Be(0, secondRun.Output);
        var secondPublished = _received.Published.Skip(firstPublished.Count).Should().ContainSingle().Subject;
        var secondHidden = _received.Hidden.Skip(firstHidden.Count).Should().ContainSingle().Subject;
        secondPublished.Body.Should().BeEquivalentTo(published.Body);
        secondHidden.Body.Should().Be(hidden.Body);
        secondPublished.CorrelationId.Should().Be(secondHidden.CorrelationId);
        secondPublished.CorrelationId.Should().NotBe(firstRunId);
        var recipesAfter = await GetRecipeRowsAsync();
        recipesAfter.Should().BeEquivalentTo(recipesBefore);
        await consumer.StopAsync(CancellationToken);
    }

    private static CreateRecipeRequestDto CompleteRecipe(
        Guid id,
        string name)
    {
        return new CreateRecipeRequestDto(
            id,
            name,
            Ingredients: [new IngredientParams("Water", 1m, null)],
            Steps: ["Boil"]);
    }

    private static void AssertIdentity<TEvent>(
        IncomingMessage<TEvent> message,
        IReadOnlyList<OutboxMessage> outbox)
        where TEvent : IIntegrationEvent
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

    /// <summary>Starts a service that consumes both recipe messages, and waits until its queues are consumed.</summary>
    private async Task<IHost> StartConsumerAsync()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration.AddInMemoryCollection(fixture.RabbitMq.CreateSettings());
        builder.Services.AddSingleton(_received);
        builder.Services.AddDbContext<ConsumerDbContext>(options =>
            options.UseNpgsql(fixture.ConsumerDatabase.ConnectionString));
        builder.Services.AddMessageConsumer<ConsumerDbContext, RecipePublishedIntegrationEvent, RecipePublishedRecorder>(
            builder.Configuration,
            _service);
        builder.Services.AddMessageConsumer<ConsumerDbContext, RecipeHiddenIntegrationEvent, RecipeHiddenRecorder>(
            builder.Configuration,
            _service);

        var host = builder.Build();
        await host.StartAsync(CancellationToken);

        await using var connection = await fixture.RabbitMq.ConnectAsync();
        string[] messageTypes =
        [
            RecipePublishedIntegrationEvent.MessageType,
            RecipeHiddenIntegrationEvent.MessageType
        ];
        foreach (var messageType in messageTypes)
        {
            var queue = MessagingTopology.ConsumerQueue(_service, messageType);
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
        }

        return host;
    }

    private sealed class ReceivedRecipes
    {
        public ConcurrentQueue<IncomingMessage<RecipePublishedIntegrationEvent>> Published { get; } = new();

        public ConcurrentQueue<IncomingMessage<RecipeHiddenIntegrationEvent>> Hidden { get; } = new();

        public IEnumerable<Guid> MessageIds =>
            Published.Select(m => m.MessageId).Concat(Hidden.Select(m => m.MessageId));
    }

    private sealed class RecipePublishedRecorder(ReceivedRecipes received)
        : IMessageHandler<RecipePublishedIntegrationEvent>
    {
        public Task HandleAsync(
            IncomingMessage<RecipePublishedIntegrationEvent> message,
            CancellationToken cancellationToken)
        {
            received.Published.Enqueue(message);
            return Task.CompletedTask;
        }
    }

    private sealed class RecipeHiddenRecorder(ReceivedRecipes received)
        : IMessageHandler<RecipeHiddenIntegrationEvent>
    {
        public Task HandleAsync(
            IncomingMessage<RecipeHiddenIntegrationEvent> message,
            CancellationToken cancellationToken)
        {
            received.Hidden.Enqueue(message);
            return Task.CompletedTask;
        }
    }
}
