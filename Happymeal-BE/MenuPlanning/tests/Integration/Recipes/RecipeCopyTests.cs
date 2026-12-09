using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Happymeal.Testing;

namespace Happymeal.MenuPlanning.IntegrationTests.Recipes;

/// <summary>What the service keeps when the recipe book publishes and hides recipes, in any order and any number of times.</summary>
public class RecipeCopyTests(RabbitMqFixture rabbitMq, MenuPlanningDatabaseFixture database)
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
    public async Task Startup_DeclaresTheQueuesOfTheContractWithTheirFailedQueues()
    {
        (await _harness.QueueExistsAsync("menuplanning.recipe-published")).Should().BeTrue();
        (await _harness.QueueExistsAsync("menuplanning.recipe-published.failed")).Should().BeTrue();
        (await _harness.QueueExistsAsync("menuplanning.recipe-hidden")).Should().BeTrue();
        (await _harness.QueueExistsAsync("menuplanning.recipe-hidden.failed")).Should().BeTrue();
    }

    [Fact]
    public async Task Published_AppearsInTheListWithItsNameAndServings()
    {
        var recipeId = Guid.CreateVersion7();

        var message = await _harness.PublishAsync(recipeId, version: 1, "Lentils", servings: 4);
        await _harness.WaitUntilProcessedAsync(message);

        var recipes = await _harness.GetRecipesAsync();
        recipes.Should().ContainSingle().Which.Should().Be(new RecipeItem(recipeId, "Lentils", 4));
    }

    [Fact]
    public async Task Published_WithoutServings_AppearsWithNullServings()
    {
        var recipeId = Guid.CreateVersion7();

        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, 1, "Salad", servings: null));

        (await _harness.GetRecipesAsync()).Should().ContainSingle().Which.Servings.Should().BeNull();
    }

    [Fact]
    public async Task Hidden_DisappearsFromTheListButTheCopyIsKeptWithItsLastName()
    {
        var recipeId = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, 1, "Lentils", 2));

        await _harness.WaitUntilProcessedAsync(await _harness.HideAsync(recipeId, version: 2));

        (await _harness.GetRecipesAsync()).Should().BeEmpty();
        var copy = await _harness.FindAsync(recipeId);
        copy.Should().NotBeNull();
        copy.IsHidden.Should().BeTrue();
        copy.Name.Should().Be("Lentils");
        copy.Servings.Should().Be(2);
        copy.Version.Should().Be(2);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 1)]
    public async Task HiddenArrivingFirst_LeavesTheRecipeHidden_WhenPublishedHasTheSameOrALowerVersion(
        int hiddenVersion,
        int publishedVersion)
    {
        var recipeId = Guid.CreateVersion7();

        await _harness.WaitUntilProcessedAsync(await _harness.HideAsync(recipeId, hiddenVersion));
        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, publishedVersion, "Lentils"));

        (await _harness.GetRecipesAsync()).Should().BeEmpty();
        var copy = await _harness.FindAsync(recipeId);
        copy!.IsHidden.Should().BeTrue();
        copy.Version.Should().Be(hiddenVersion);
    }

    [Fact]
    public async Task HiddenArrivingFirst_IsRememberedEvenIfTheRecipeWasNeverSeen()
    {
        var recipeId = Guid.CreateVersion7();

        await _harness.WaitUntilProcessedAsync(await _harness.HideAsync(recipeId, version: 3));

        var copy = await _harness.FindAsync(recipeId);
        copy.Should().NotBeNull();
        copy.IsHidden.Should().BeTrue();
        copy.HouseholdId.Should().Be(_harness.HouseholdId);
        copy.Version.Should().Be(3);
    }

    [Fact]
    public async Task PublishedWithAHigherVersion_AfterAHidden_MakesTheRecipeAvailableAgain()
    {
        var recipeId = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(await _harness.HideAsync(recipeId, 2));

        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, 3, "Lentils"));

        (await _harness.GetRecipesAsync()).Should().ContainSingle().Which.Name.Should().Be("Lentils");
    }

    [Fact]
    public async Task RepeatedMessage_ChangesNothing()
    {
        var recipeId = Guid.CreateVersion7();
        var messageId = await _harness.PublishAsync(recipeId, 1, "Lentils");
        await _harness.WaitUntilProcessedAsync(messageId);
        var marker = await _harness.PublishAsync(Guid.CreateVersion7(), 1, "Marker");

        // The same message id, with a body that would change the recipe if it were applied.
        await _harness.PublishAsync(recipeId, 1, "Changed", messageId: messageId);
        await _harness.WaitUntilProcessedAsync(marker);

        (await _harness.CountInboxEntriesAsync(messageId)).Should().Be(1);
        (await _harness.CountCopiesAsync(recipeId)).Should().Be(1);
        (await _harness.FindAsync(recipeId))!.Name.Should().Be("Lentils");
    }

    [Fact]
    public async Task LowerVersion_IsIgnored_InBothMessages()
    {
        var recipeId = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(await _harness.PublishAsync(recipeId, 5, "Lentils", 2));

        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(recipeId, 4, "Old name", 9),
            await _harness.HideAsync(recipeId, 4));

        var copy = await _harness.FindAsync(recipeId);
        copy!.Name.Should().Be("Lentils");
        copy.Servings.Should().Be(2);
        copy.IsHidden.Should().BeFalse();
        copy.Version.Should().Be(5);
        (await _harness.GetRecipesAsync()).Should().ContainSingle();
    }

    [Fact]
    public async Task ASameVersionSentAgainWithNewMessageIds_ChangesNothing_AsResendRecipesDoes()
    {
        // resend-recipes queues the current state of every recipe again, with new message ids.
        var visible = Guid.CreateVersion7();
        var hidden = Guid.CreateVersion7();
        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(visible, 2, "Lentils", 2),
            await _harness.PublishAsync(hidden, 2, "Soup", 3),
            await _harness.HideAsync(hidden, 3));

        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(visible, 2, "Lentils", 2),
            await _harness.HideAsync(hidden, 3));

        (await _harness.GetRecipesAsync()).Should().ContainSingle().Which.Should().Be(new RecipeItem(visible, "Lentils", 2));
        var copy = await _harness.FindAsync(hidden);
        copy!.IsHidden.Should().BeTrue();
        copy.Name.Should().Be("Soup");
        copy.Version.Should().Be(3);
        (await _harness.CountCopiesAsync(visible)).Should().Be(1);
        (await _harness.CountCopiesAsync(hidden)).Should().Be(1);
    }

    [Fact]
    public async Task ResendingToAServiceThatNeverSawTheRecipes_FillsTheList()
    {
        var recipes = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };

        await _harness.WaitUntilProcessedAsync(
            await _harness.PublishAsync(recipes[0], 7, "Burger"),
            await _harness.PublishAsync(recipes[1], 4, "Apple pie"));

        (await _harness.GetRecipesAsync()).Select(recipe => recipe.Name).Should().Equal("Apple pie", "Burger");
    }
}
