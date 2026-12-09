using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.UnitTests.Domain;

public class RecipeTests
{
    private static readonly Guid RecipeId = Guid.CreateVersion7();
    private static readonly Guid HouseholdId = Guid.CreateVersion7();

    private static Recipe Published(int version = 3)
    {
        return Recipe.CreatePublished(RecipeId, HouseholdId, version, "Lentils", 2);
    }

    [Fact]
    public void CreatePublished_IsAvailable()
    {
        var recipe = Published();

        recipe.IsHidden.Should().BeFalse();
        recipe.Version.Should().Be(3);
        recipe.Name.Should().Be("Lentils");
        recipe.Servings.Should().Be(2);
        recipe.HouseholdId.Should().Be(HouseholdId);
    }

    [Fact]
    public void CreateHidden_RemembersARecipeThatWasNeverSeen()
    {
        var recipe = Recipe.CreateHidden(RecipeId, HouseholdId, 4);

        recipe.IsHidden.Should().BeTrue();
        recipe.Version.Should().Be(4);
        recipe.Name.Should().BeEmpty();
    }

    [Fact]
    public void ApplyPublished_WithAHigherVersion_ReplacesTheContent()
    {
        var recipe = Published();

        recipe.ApplyPublished(4, "Red lentils", null).Should().BeTrue();

        recipe.Version.Should().Be(4);
        recipe.Name.Should().Be("Red lentils");
        recipe.Servings.Should().BeNull();
        recipe.IsHidden.Should().BeFalse();
    }

    [Fact]
    public void ApplyPublished_WithALowerVersion_IsIgnored()
    {
        var recipe = Published();

        recipe.ApplyPublished(2, "Old", 9).Should().BeFalse();

        recipe.Version.Should().Be(3);
        recipe.Name.Should().Be("Lentils");
        recipe.Servings.Should().Be(2);
    }

    [Fact]
    public void ApplyPublished_WithTheSameVersion_IsHarmless()
    {
        var recipe = Published();

        recipe.ApplyPublished(3, "Lentils", 2).Should().BeTrue();

        recipe.Version.Should().Be(3);
        recipe.Name.Should().Be("Lentils");
        recipe.IsHidden.Should().BeFalse();
    }

    [Fact]
    public void ApplyHidden_WithAHigherVersion_HidesTheRecipeAndKeepsTheName()
    {
        var recipe = Published();

        recipe.ApplyHidden(4).Should().BeTrue();

        recipe.IsHidden.Should().BeTrue();
        recipe.Version.Should().Be(4);
        recipe.Name.Should().Be("Lentils");
        recipe.Servings.Should().Be(2);
    }

    [Fact]
    public void ApplyHidden_WithTheSameVersion_HidesTheRecipe()
    {
        var recipe = Published();

        recipe.ApplyHidden(3).Should().BeTrue();

        recipe.IsHidden.Should().BeTrue();
    }

    [Fact]
    public void ApplyHidden_WithALowerVersion_IsIgnored()
    {
        var recipe = Published();

        recipe.ApplyHidden(2).Should().BeFalse();

        recipe.IsHidden.Should().BeFalse();
        recipe.Version.Should().Be(3);
    }

    [Fact]
    public void ApplyHidden_Twice_IsHarmless()
    {
        var recipe = Published();
        recipe.ApplyHidden(4);

        recipe.ApplyHidden(4).Should().BeTrue();

        recipe.IsHidden.Should().BeTrue();
        recipe.Version.Should().Be(4);
        recipe.Name.Should().Be("Lentils");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(3)]
    [InlineData(2)]
    public void ApplyPublished_AfterAHiddenOfTheSameOrAHigherVersion_LeavesItHidden(int hiddenVersion)
    {
        var recipe = Recipe.CreateHidden(RecipeId, HouseholdId, hiddenVersion);

        recipe.ApplyPublished(Math.Min(hiddenVersion, 3), "Lentils", 2);

        recipe.IsHidden.Should().BeTrue();
        recipe.Version.Should().Be(hiddenVersion);
    }

    [Fact]
    public void ApplyPublished_AfterAHiddenOfTheSameVersion_FillsTheNameThatWasUnknown()
    {
        var recipe = Recipe.CreateHidden(RecipeId, HouseholdId, 3);

        recipe.ApplyPublished(3, "Lentils", 2);

        recipe.IsHidden.Should().BeTrue();
        recipe.Name.Should().Be("Lentils");
    }

    [Fact]
    public void ApplyPublished_AfterAHiddenOfALowerVersion_MakesItAvailableAgain()
    {
        var recipe = Recipe.CreateHidden(RecipeId, HouseholdId, 2);

        recipe.ApplyPublished(3, "Lentils", 2).Should().BeTrue();

        recipe.IsHidden.Should().BeFalse();
        recipe.Version.Should().Be(3);
    }
}
