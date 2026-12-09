using Happymeal.Common.Validation;
using Happymeal.Domain;
using Happymeal.Domain.Params;

namespace Happymeal.UnitTests.Domain;

public class IngredientRemarkTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" picada ", "picada")]
    public void Create_WhenRemarkIsGiven_ShouldTrimItAndStoreBlankAsNull(
        string? remark,
        string? expected)
    {
        // Arrange
        var parameters = new RecipeParams(
            Name: "Soup",
            Ingredients: [new("ajo", Remark: remark)]);

        // Act
        var result = Recipe.Create(Guid.CreateVersion7(), Household.DefaultId, parameters);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Ingredients.Single().Remark.Should().Be(expected);
    }

    [Fact]
    public void Validate_WhenTrimmedRemarkMatchesTheLimit_ShouldAcceptIt()
    {
        // Arrange
        var remark = $" {new string('r', RecipeIngredient.RemarkMaxLength)} ";
        var parameters = new RecipeParams(
            Name: "Soup",
            Ingredients: [new("ajo", Remark: remark)]);

        // Act
        var failures = parameters.Validate();

        // Assert
        failures.Should().BeEmpty();
    }

    [Fact]
    public void Validate_WhenRemarkExceedsTheLimit_ShouldReturnMaxLengthFailure()
    {
        // Arrange
        var remark = new string('r', RecipeIngredient.RemarkMaxLength + 1);
        var parameters = new RecipeParams(
            Name: "Soup",
            Ingredients: [new("ajo", Remark: remark)]);

        // Act
        var failures = parameters.Validate();

        // Assert
        var failure = failures.Should().ContainSingle().Which;
        failure.PropertyName.Should().Be("Ingredients[0].Remark");
        failure.Code.Should().Be(ValidationErrorCodes.MaxLength);
        failure.Parameters.Should().ContainKey("max").WhoseValue.Should().Be(200);
    }
}
