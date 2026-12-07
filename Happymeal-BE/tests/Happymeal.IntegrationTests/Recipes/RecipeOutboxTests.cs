using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.Domain;
using Happymeal.Domain.Events;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Outbox;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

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
    public async Task CreateAsync_WhenRequestIsValid_ShouldStageRecipeCreatedMessageInOutbox()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            RecipesRoute, new CreateRecipeRequestDto(null, "Burger", null), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var messages = await GetOutboxMessagesAsync();
        messages.Should().ContainSingle(m => m.Type == typeof(RecipeCreatedDomainEvent).FullName);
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
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var orphan = OutboxMessage.Create(new RecipeUpdatedDomainEvent(recipeId, "Burger"), DateTimeOffset.UtcNow);

        // Act
        await SeedAsync(db => db.OutboxMessages.AddAsync(orphan, CancellationToken).AsTask());
        var message = await WaitForMessageAsync(m => m.DeadLetteredOn is not null);

        // Assert
        message.DeadLetteredOn.Should().NotBeNull();
        message.ProcessedOn.Should().NotBeNull();
        message.Attempts.Should().Be(1);
        message.Error.Should().Contain($"Recipe {recipeId} was not found.");
    }

    [Fact]
    public async Task UpdateAsync_WhenRequestIsValid_ShouldStageRecipeUpdatedMessageInOutbox()
    {
        // Arrange
        var recipe = Recipe.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new RecipeParams("Burger", null)).Value;
        await SeedAsync(db => db.Recipes.AddAsync(recipe, CancellationToken).AsTask());

        // Act
        var response = await Client.PutAsJsonAsync(
            $"{RecipesRoute}/{recipe.Id}", new UpdateRecipeRequestDto("Burger XL", null), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var messages = await GetOutboxMessagesAsync();
        messages.Should().ContainSingle(m => m.Type == typeof(RecipeUpdatedDomainEvent).FullName);
    }

    [Fact]
    public async Task HideAsync_WhenRecipeExists_ShouldStageRecipeHiddenMessageInOutbox()
    {
        // Arrange
        var recipe = Recipe.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new RecipeParams("Burger", null)).Value;
        await SeedAsync(db => db.Recipes.AddAsync(recipe, CancellationToken).AsTask());

        // Act
        var response = await Client.DeleteAsync($"{RecipesRoute}/{recipe.Id}", CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var messages = await GetOutboxMessagesAsync();
        messages.Should().ContainSingle(m => m.Type == typeof(RecipeHiddenDomainEvent).FullName);
    }
}
