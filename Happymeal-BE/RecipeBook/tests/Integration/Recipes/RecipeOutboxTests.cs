using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Happymeal.API.Dtos;
using Happymeal.Contracts;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.IntegrationTests.Recipes;

public class RecipeOutboxTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string RecipesRoute = "api/recipes";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private Task<List<OutboxMessage>> GetOutboxMessagesAsync()
        => QueryAsync(db => db.OutboxMessages.AsNoTracking().ToListAsync(CancellationToken));

    private async Task<OutboxMessage> WaitForMessageAsync(Func<OutboxMessage, bool> isDone)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (true)
        {
            var message = (await GetOutboxMessagesAsync()).Single();
            if (isDone(message) || DateTime.UtcNow >= deadline)
            {
                return message;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), CancellationToken);
        }
    }

    [Fact]
    public async Task Changes_WhenADraftIsPublishedAndThenHidden_ShouldStoreOnlyThePublicationAndTheHiding()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var recipeRoute = $"{RecipesRoute}/{recipeId}";
        var createRequest = new CreateRecipeRequestDto(recipeId, "Burger");
        var updateRequest = new UpdateRecipeRequestDto(
            "Burger XL",
            Ingredients: [new IngredientParams("Beef", 200m, "g")],
            Steps: ["Cook"],
            Tags: ["dinner"]);

        // Act
        var createResponse = await Client.PostAsJsonAsync(RecipesRoute, createRequest, CancellationToken);
        var updateResponse = await Client.PutAsJsonAsync(recipeRoute, updateRequest, CancellationToken);
        var draftMessages = await GetOutboxMessagesAsync();
        var publishResponse = await Client.PostAsync($"{recipeRoute}/publish", null, CancellationToken);
        var repeatedPublishResponse = await Client.PostAsync($"{recipeRoute}/publish", null, CancellationToken);
        var hideResponse = await Client.DeleteAsync(recipeRoute, CancellationToken);
        var repeatedHideResponse = await Client.DeleteAsync(recipeRoute, CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        repeatedPublishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        repeatedHideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        draftMessages.Should().BeEmpty();
        var messages = await GetOutboxMessagesAsync();
        messages.Should().HaveCount(2).And.OnlyContain(m => m.SchemaVersion == 1);
        var publication = messages.Should().ContainSingle(m => m.Type == "recipe.published").Subject;
        var published = JsonSerializer.Deserialize<RecipePublishedIntegrationEvent>(
            publication.Payload,
            JsonSerializerOptions.Web)!;
        published.RecipeId.Should().Be(recipeId);
        published.Version.Should().Be(3);
        published.Name.Should().Be("Burger XL");
        published.Ingredients.Should().ContainSingle().Which.Should()
            .Be(new RecipePublishedIngredient(0, "Beef", 200m, "g", null));
        published.Tags.Should().Equal("dinner");
        var hiding = messages.Should().ContainSingle(m => m.Type == "recipe.hidden").Subject;
        var hidden = JsonSerializer.Deserialize<RecipeHiddenIntegrationEvent>(hiding.Payload, JsonSerializerOptions.Web);
        hidden.Should().Be(new RecipeHiddenIntegrationEvent(recipeId, Domain.Household.DefaultId, Version: 4));
    }

    [Fact]
    public async Task Publish_WhenTheRequestIsPartOfATrace_ShouldStoreTheTraceContextWithTheMessage()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var recipeRoute = $"{RecipesRoute}/{recipeId}";
        var traceId = ActivityTraceId.CreateRandom();
        await Client.PostAsJsonAsync(RecipesRoute, new CreateRecipeRequestDto(recipeId, "Burger"), CancellationToken);
        await Client.PutAsJsonAsync(
            recipeRoute,
            new UpdateRecipeRequestDto("Burger", Ingredients: [new IngredientParams("Beef", 200m, "g")], Steps: ["Cook"]),
            CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{recipeRoute}/publish");
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");

        // Act
        var response = await Client.SendAsync(request, CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var message = (await GetOutboxMessagesAsync()).Single();
        message.TraceParent.Should().MatchRegex($"^00-{traceId}-[0-9a-f]{{16}}-01$");
    }

    [Fact]
    public async Task HideAsync_WhenTheRecipeIsADraft_ShouldStoreNoMessage()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var recipeRoute = $"{RecipesRoute}/{recipeId}";
        var createResponse = await Client.PostAsJsonAsync(
            RecipesRoute,
            new CreateRecipeRequestDto(recipeId, "Burger"),
            CancellationToken);

        // Act
        var hideResponse = await Client.DeleteAsync(recipeRoute, CancellationToken);
        var repeatedHideResponse = await Client.DeleteAsync(recipeRoute, CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        hideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        repeatedHideResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var messages = await GetOutboxMessagesAsync();
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_WhenRequestIsInvalid_ShouldNotStageOutboxMessage()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            RecipesRoute, new CreateRecipeRequestDto(null, "", null), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var messages = await GetOutboxMessagesAsync();
        messages.Should().BeEmpty();
    }

    [Fact]
    public async Task PublishAsync_WhenMessagingIsNotConfigured_ShouldKeepTheMessagePendingWithoutUsingAttempts()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var createResponse = await Client.PostAsJsonAsync(
            RecipesRoute,
            new CreateRecipeRequestDto(
                recipeId,
                "Burger",
                Ingredients: [new IngredientParams("Beef", 200m, "g")],
                Steps: ["Cook"]),
            CancellationToken);

        // Act
        var response = await Client.PostAsync($"{RecipesRoute}/{recipeId}/publish", null, CancellationToken);
        var message = await WaitForMessageAsync(m => m.Error is not null);
        var health = await Client.GetAsync("health", CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        health.StatusCode.Should().Be(HttpStatusCode.OK);
        message.Error.Should().Contain("Messaging is not configured.");
        message.Attempts.Should().Be(0);
        message.ProcessedOn.Should().BeNull();
        message.DeadLetteredOn.Should().BeNull();
    }

    [Fact]
    public async Task Dispatch_WhenAMessageCanNeverBeSent_ShouldSetItAsideAndRecordWhy()
    {
        // Arrange: a body over the size limit of the broker.
        var tooLarge = new RecipePublishedIntegrationEvent(
            Guid.CreateVersion7(),
            Domain.Household.DefaultId,
            Version: 1,
            Name: new string('a', 16 * 1024 * 1024),
            Servings: null,
            Tags: [],
            Ingredients: []);

        // Act
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox<HappymealDbContext>>();
            outbox.Add(tooLarge, DateTimeOffset.UtcNow);
            await scope.ServiceProvider.GetRequiredService<HappymealDbContext>().SaveChangesAsync(CancellationToken);
        }

        var message = await WaitForMessageAsync(m => m.DeadLetteredOn is not null);

        // Assert
        message.DeadLetteredOn.Should().NotBeNull();
        message.ProcessedOn.Should().NotBeNull();
        message.Attempts.Should().Be(1);
        message.Error.Should().Contain("bytes and the limit is");
    }
}
