using System.Text.Json;
using System.Text.Json.Nodes;
using Happymeal.Contracts;

namespace Happymeal.UnitTests.Contracts;

public class RecipePublishedIntegrationEventTests
{
    [Fact]
    public void Serialize_WithCamelCase_ShouldMatchTheContract()
    {
        // Arrange
        var message = new RecipePublishedIntegrationEvent(
            RecipeId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
            HouseholdId: Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Version: 3,
            Name: "Tortilla",
            Servings: null,
            Tags: ["dinner"],
            Ingredients:
            [
                new RecipePublishedIngredient(
                    Position: 0,
                    Name: "Salt",
                    Quantity: 0.5m,
                    Unit: "g",
                    Remark: null)
            ]);

        // Act
        var json = JsonSerializer.Serialize(message, JsonSerializerOptions.Web);

        // Assert
        var expected = """
            {
              "recipeId": "11111111-1111-1111-1111-111111111111",
              "householdId": "22222222-2222-2222-2222-222222222222",
              "version": 3,
              "name": "Tortilla",
              "servings": null,
              "tags": ["dinner"],
              "ingredients": [
                { "position": 0, "name": "Salt", "quantity": 0.5, "unit": "g", "remark": null }
              ]
            }
            """;
        JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(expected)).Should().BeTrue(json);
        RecipePublishedIntegrationEvent.MessageType.Should().Be("recipe.published");
        RecipePublishedIntegrationEvent.SchemaVersion.Should().Be(1);
    }
}
