using Happymeal.Domain;
using Happymeal.Domain.Params;

namespace Happymeal.UnitTests.Domain;

public class RecipeChangeCounterTests
{
    [Fact]
    public void Create_WhenRecipeIsValid_ShouldStartAtOne()
    {
        // Act
        var recipe = CreateCompleteDraft();

        // Assert
        recipe.ChangeCounter.Should().Be(1);
    }

    [Fact]
    public void Update_WhenCalledTwice_ShouldGrowEachTimeAndKeepVersion()
    {
        // Arrange
        var recipe = CreateCompleteDraft();

        // Act
        recipe.Update(new RecipeParams("Soup"));
        recipe.Update(new RecipeParams("Stew"));

        // Assert
        recipe.ChangeCounter.Should().Be(3);
        recipe.Version.Should().Be(1);
    }

    [Fact]
    public void Update_WhenContentIsInvalid_ShouldNotGrow()
    {
        // Arrange
        var recipe = CreateCompleteDraft();

        // Act
        var result = recipe.Update(new RecipeParams(" "));

        // Assert
        result.IsFailure.Should().BeTrue();
        recipe.ChangeCounter.Should().Be(1);
    }

    [Fact]
    public void Update_WhenRecipeIsPublished_ShouldNotGrow()
    {
        // Arrange
        var recipe = CreateCompleteDraft();
        recipe.Publish();

        // Act
        recipe.Update(new RecipeParams("Soup"));

        // Assert
        recipe.ChangeCounter.Should().Be(2);
    }

    [Fact]
    public void Publish_WhenCalledTwice_ShouldGrowOnlyOnce()
    {
        // Arrange
        var recipe = CreateCompleteDraft();

        // Act
        recipe.Publish();
        recipe.Publish();

        // Assert
        recipe.ChangeCounter.Should().Be(2);
        recipe.Version.Should().Be(1);
    }

    [Fact]
    public void Publish_WhenDraftIsIncomplete_ShouldNotGrow()
    {
        // Arrange
        var recipe = Recipe.Create(Guid.NewGuid(), Household.DefaultId, new RecipeParams("Tortilla")).Value;

        // Act
        recipe.Publish();

        // Assert
        recipe.ChangeCounter.Should().Be(1);
    }

    [Fact]
    public void Hide_WhenCalledTwice_ShouldGrowOnlyOnce()
    {
        // Arrange
        var recipe = CreateCompleteDraft();

        // Act
        recipe.Hide();
        recipe.Hide();

        // Assert
        recipe.ChangeCounter.Should().Be(2);
        recipe.Version.Should().Be(1);
    }

    [Fact]
    public void Publish_WhenRecipeIsHidden_ShouldNotGrow()
    {
        // Arrange
        var recipe = CreateCompleteDraft();
        recipe.Hide();

        // Act
        recipe.Publish();

        // Assert
        recipe.ChangeCounter.Should().Be(2);
    }

    private static Recipe CreateCompleteDraft()
    {
        var content = new RecipeParams(
            Name: "Tortilla",
            Ingredients: [new("Sal")],
            Steps: ["Mezclar"]);

        return Recipe.Create(Guid.NewGuid(), Household.DefaultId, content).Value;
    }
}
