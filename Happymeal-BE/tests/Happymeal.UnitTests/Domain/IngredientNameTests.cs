using Happymeal.Domain;
using Happymeal.Domain.Params;

namespace Happymeal.UnitTests.Domain;

public class IngredientNameTests
{
    [Theory]
    [InlineData(" TÓRTILLA ", "tortilla")]
    // The first spelling uses a combining diaeresis; the second uses a composed ü.
    [InlineData("pingüino", "PINGÜINO")]
    public void Create_WhenIngredientNamesDifferOnlyByConfirmedRules_ShouldKeepBothInOrder(
        string firstName,
        string secondName)
    {
        // Arrange
        var parameters = new RecipeParams(
            Name: "Soup",
            Ingredients: [new(firstName), new(secondName)]);

        // Act
        var result = Recipe.Create(Guid.CreateVersion7(), Household.DefaultId, parameters);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Ingredients.Select(ingredient => ingredient.Name).Should().Equal(firstName.Trim(), secondName.Trim());
        result.Value.Ingredients.Select(ingredient => ingredient.Position).Should().Equal(0, 1);
    }
}
