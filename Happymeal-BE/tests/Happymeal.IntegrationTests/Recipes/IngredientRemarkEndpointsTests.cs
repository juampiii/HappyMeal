using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Happymeal.API.Dtos;
using Happymeal.Application.Features.Recipes;
using Happymeal.Domain.Params;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.IntegrationTests.Recipes;

public class IngredientRemarkEndpointsTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string RecipesRoute = "api/recipes";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateAndUpdateAsync_WhenIngredientsHaveRemarksAndNewUnits_ShouldPersistAndReturnThem()
    {
        // Arrange
        var createRequest = new CreateRecipeRequestDto(
            Id: null,
            Name: "Soup",
            Ingredients: [new("ajo", 2m, "diente", " picado "), new("tomate", 1m, "lata", "   ")]);
        var updateRequest = new UpdateRecipeRequestDto(
            Name: "Soup",
            Ingredients: [new("ajo", 1m, "lata"), new("sal", Unit: "diente", Remark: "al gusto")]);

        // Act
        var createResponse = await Client.PostAsJsonAsync(RecipesRoute, createRequest, CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await createResponse.Content.ReadFromJsonAsync<RecipeDto>(CancellationToken);
        var recipeRoute = $"{RecipesRoute}/{created!.Id}";
        var afterCreate = await Client.GetFromJsonAsync<RecipeDto>(recipeRoute, CancellationToken);
        afterCreate!.Ingredients.Should().Equal(
            new IngredientParams("ajo", 2m, "diente", "picado"),
            new IngredientParams("tomate", 1m, "lata"));

        // Act
        var updateResponse = await Client.PutAsJsonAsync(recipeRoute, updateRequest, CancellationToken);

        // Assert
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterUpdate = await Client.GetFromJsonAsync<RecipeDto>(recipeRoute, CancellationToken);
        afterUpdate!.Ingredients.Should().Equal(updateRequest.Ingredients);
    }

    [Fact]
    public async Task CreateAsync_WhenRemarkIsTooLong_ShouldReturnFieldErrorAndNotPersist()
    {
        // Arrange
        var request = new CreateRecipeRequestDto(
            Id: null,
            Name: "Soup",
            Ingredients: [new("ajo", Remark: new string('r', 201))]);

        // Act
        var response = await Client.PostAsJsonAsync(RecipesRoute, request, CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
        problem.GetProperty("code").GetString().Should().Be("validation.failed");
        var failure = problem.GetProperty("validationErrors").GetProperty("ingredients[0].remark")[0];
        failure.GetProperty("code").GetString().Should().Be("validation.maxLength");
        failure.GetProperty("parameters").GetProperty("max").GetInt32().Should().Be(200);

        var count = await QueryAsync(db => db.Recipes.CountAsync(CancellationToken));
        count.Should().Be(0);
    }
}
