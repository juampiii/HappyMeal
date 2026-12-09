using System.Net;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Happymeal.Testing;

namespace Happymeal.MenuPlanning.IntegrationTests.Recipes;

/// <summary>GET /api/menus/recipes: what the picker of the menu offers.</summary>
public class AvailableRecipesEndpointTests(RabbitMqFixture rabbitMq, MenuPlanningDatabaseFixture database)
    : IClassFixture<RabbitMqFixture>, IClassFixture<MenuPlanningDatabaseFixture>, IAsyncLifetime
{
    private RecipeCopyHarness _harness = null!;

    public async ValueTask InitializeAsync()
    {
        _harness = new RecipeCopyHarness(rabbitMq, database);
        await _harness.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _harness.DisposeAsync();
    }

    [Fact]
    public async Task Get_Answers401WithoutASession()
    {
        using var response = await _harness.GetRecipesWithoutSessionAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WithNothingPublished_AnswersAnEmptyList()
    {
        var recipes = await _harness.GetRecipesAsync();

        recipes.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_NeverShowsARecipeOfAnotherHousehold()
    {
        var otherHousehold = Guid.CreateVersion7();
        var mine = Guid.CreateVersion7();
        var theirs = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(mine, 1, "Lentils"),
            await _harness.PublishAsync(theirs, 1, "Secret stew", householdId: otherHousehold));

        var recipes = await _harness.GetRecipesAsync();
        var theirRecipes = await _harness.GetRecipesAsync(householdId: otherHousehold);

        recipes.Should().ContainSingle().Which.Id.Should().Be(mine);
        theirRecipes.Should().ContainSingle().Which.Id.Should().Be(theirs);
    }

    [Fact]
    public async Task Get_FiltersByNameIgnoringCase_AndOrdersByName()
    {
        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Tomato soup"),
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Chicken Soup"),
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Burger"),
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "apple pie"));

        var filtered = await _harness.GetRecipesAsync("SOUP");
        var all = await _harness.GetRecipesAsync();
        var none = await _harness.GetRecipesAsync("pasta");
        var blank = await _harness.GetRecipesAsync("  ");

        filtered.Select(recipe => recipe.Name).Should().Equal("Chicken Soup", "Tomato soup");
        all.Select(recipe => recipe.Name).Should().Equal("apple pie", "Burger", "Chicken Soup", "Tomato soup");
        none.Should().BeEmpty();
        blank.Should().HaveCount(4);
    }

    [Fact]
    public async Task Get_TreatsTheWildcardsOfTheFilterAsText()
    {
        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "100% juice"),
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Burger"),
            await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Mixed_salad"));

        (await _harness.GetRecipesAsync("%")).Should().ContainSingle().Which.Name.Should().Be("100% juice");
        (await _harness.GetRecipesAsync("_")).Should().ContainSingle().Which.Name.Should().Be("Mixed_salad");
    }

    [Fact]
    public async Task Get_AnswersAtMost100Recipes()
    {
        var messages = new List<Guid>();
        for (var number = 0; number < 101; number++)
        {
            messages.Add(await _harness.PublishAsync(Guid.CreateVersion7(), 1, $"Recipe {number:000}"));
        }

        await _harness.WaitUntilProcessedAsync([.. messages]);

        var recipes = await _harness.GetRecipesAsync();
        recipes.Should().HaveCount(100);
        recipes[0].Name.Should().Be("Recipe 000");
        recipes[^1].Name.Should().Be("Recipe 099");
    }

    [Fact]
    public async Task Get_HidesTheRecipeAfterItIsHidden()
    {
        var recipeId = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, 1, "Lentils"));
        (await _harness.GetRecipesAsync()).Should().ContainSingle();

        await _harness.WaitUntilProcessedAsync(await _harness.HideAsync(recipeId, 2));

        (await _harness.GetRecipesAsync("Lent")).Should().BeEmpty();
    }
}
