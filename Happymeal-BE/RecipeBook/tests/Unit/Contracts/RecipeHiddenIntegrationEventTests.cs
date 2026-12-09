using System.Text.Json;
using System.Text.Json.Nodes;
using Happymeal.Contracts;

namespace Happymeal.UnitTests.Contracts;

public class RecipeHiddenIntegrationEventTests
{
    [Fact]
    public void Serialize_WithCamelCase_ShouldMatchTheContract()
    {
        // Arrange
        var message = new RecipeHiddenIntegrationEvent(
            RecipeId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
            HouseholdId: Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Version: 4);

        // Act
        var json = JsonSerializer.Serialize(message, JsonSerializerOptions.Web);

        // Assert
        var expected = """
            {
              "recipeId": "11111111-1111-1111-1111-111111111111",
              "householdId": "22222222-2222-2222-2222-222222222222",
              "version": 4
            }
            """;
        JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(expected)).Should().BeTrue(json);
        RecipeHiddenIntegrationEvent.MessageType.Should().Be("recipe.hidden");
        RecipeHiddenIntegrationEvent.SchemaVersion.Should().Be(1);
    }
}
