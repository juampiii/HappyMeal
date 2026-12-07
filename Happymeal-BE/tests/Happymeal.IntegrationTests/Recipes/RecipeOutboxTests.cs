using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Happymeal.API.Dtos;
using Happymeal.Contracts;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging;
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
    public async Task Changes_WhenARecipeIsCreatedUpdatedPublishedAndHidden_ShouldStoreItsStateAtEachChange()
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

        var messages = await GetOutboxMessagesAsync();
        messages.Should().OnlyContain(m => m.Type == "recipe.changed" && m.SchemaVersion == 1);
        var bodies = messages
            .Select(m => JsonSerializer.Deserialize<RecipeChangedIntegrationEvent>(m.Payload, JsonSerializerOptions.Web)!)
            .OrderBy(body => body.Version)
            .ToList();
        bodies.Select(body => (body.RecipeId, body.Version, body.Status, body.Name)).Should().Equal(
            (recipeId, 1, RecipeChangedStatus.Draft, "Burger"),
            (recipeId, 2, RecipeChangedStatus.Draft, "Burger XL"),
            (recipeId, 3, RecipeChangedStatus.Published, "Burger XL"),
            (recipeId, 4, RecipeChangedStatus.Hidden, "Burger XL"));
        bodies[0].Ingredients.Should().BeEmpty();
        bodies[1].Ingredients.Should().ContainSingle().Which.Should()
            .Be(new RecipeChangedIngredient(0, "Beef", 200m, "g", null));
        bodies[1].Tags.Should().Equal("dinner");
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
    public async Task CreateAsync_WhenMessagingIsNotConfigured_ShouldKeepTheMessagePendingWithoutUsingAttempts()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            RecipesRoute, new CreateRecipeRequestDto(null, "Burger", null), CancellationToken);
        var message = await WaitForMessageAsync(m => m.Error is not null);
        var health = await Client.GetAsync("health", CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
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
        var tooLarge = new RecipeChangedIntegrationEvent(
            Guid.CreateVersion7(),
            Domain.Household.DefaultId,
            Version: 1,
            RecipeChangedStatus.Draft,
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
