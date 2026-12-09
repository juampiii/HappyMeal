using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.Application.Features.Recipes;
using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.IntegrationTests.Household;

public class RecipeHouseholdAccessTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string RecipesRoute = "api/recipes";
    private const string OtherMemberEmail = "neighbor@example.com";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private Guid OtherHouseholdId { get; } = Guid.CreateVersion7();

    private Recipe OtherRecipe { get; set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        var household = Domain.Household.Create(OtherHouseholdId, "Neighbors");
        var member = HouseholdMember.Create(
            Guid.CreateVersion7(),
            OtherHouseholdId,
            new HouseholdMemberParams(OtherMemberEmail)).Value;
        // Complete enough to be published, so only the household can stop the publication.
        OtherRecipe = Recipe.Create(Guid.CreateVersion7(), OtherHouseholdId, new RecipeParams(
            Name: "Soup",
            Ingredients: [new("Water")],
            Steps: ["Boil"])).Value;

        await SeedAsync(db =>
        {
            db.Households.Add(household);
            db.HouseholdMembers.Add(member);
            db.Recipes.Add(OtherRecipe);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task GetAllAsync_WhenAnotherHouseholdHasRecipes_ShouldListOnlyTheCallersOnes()
    {
        // Arrange
        var ownRecipe = await CreateRecipeAsync(Client, "Salad");
        using var otherClient = CreateOtherMemberClient();

        // Act
        var ownListing = await Client.GetFromJsonAsync<RecipeDto[]>(RecipesRoute, CancellationToken);
        var otherListing = await otherClient.GetFromJsonAsync<RecipeDto[]>(RecipesRoute, CancellationToken);

        // Assert
        ownListing!.Select(recipe => recipe.Id).Should().Equal(ownRecipe.Id);
        otherListing!.Select(recipe => recipe.Id).Should().Equal(OtherRecipe.Id);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("PUT", "")]
    [InlineData("POST", "/publish")]
    [InlineData("DELETE", "")]
    public async Task SendAsync_WhenRecipeBelongsToAnotherHousehold_ShouldReturnNotFoundAndKeepIt(
        string method,
        string suffix)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(method), $"{RecipesRoute}/{OtherRecipe.Id}{suffix}");
        if (method == "PUT")
        {
            request.Content = JsonContent.Create(new UpdateRecipeRequestDto(Name: "Taken over"));
        }

        // Act
        var response = await Client.SendAsync(request, CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(CancellationToken);
        problem!.Extensions["code"]!.ToString().Should().Be(RecipeErrorCodes.NotFound);

        var stored = await QueryAsync(db => db.Recipes.AsNoTracking()
            .SingleAsync(recipe => recipe.Id == OtherRecipe.Id, CancellationToken));
        stored.Name.Should().Be("Soup");
        stored.IsPublished.Should().BeFalse();
        stored.IsHidden.Should().BeFalse();
        stored.ModifiedOn.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_WhenAnotherHouseholdUsesTheName_ShouldCreateRecipeInTheCallersHousehold()
    {
        // Act
        var created = await CreateRecipeAsync(Client, "Soup");

        // Assert
        var householdId = await GetHouseholdIdAsync(created.Id);
        householdId.Should().Be(Domain.Household.DefaultId);
    }

    [Fact]
    public async Task CreateAsync_WhenCallerBelongsToAnotherHousehold_ShouldCreateRecipeThere()
    {
        // Arrange
        using var otherClient = CreateOtherMemberClient();

        // Act
        var created = await CreateRecipeAsync(otherClient, "Salad");

        // Assert
        var householdId = await GetHouseholdIdAsync(created.Id);
        householdId.Should().Be(OtherHouseholdId);
    }

    [Fact]
    public async Task UpdateAsync_WhenAnotherHouseholdUsesTheName_ShouldRename()
    {
        // Arrange
        var recipe = await CreateRecipeAsync(Client, "Salad");

        // Act
        var response = await Client.PutAsJsonAsync(
            $"{RecipesRoute}/{recipe.Id}",
            new UpdateRecipeRequestDto(Name: "Soup"),
            CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(false, RecipeErrorCodes.NameAlreadyExists)]
    [InlineData(true, RecipeErrorCodes.IdAlreadyExists)]
    public async Task CreateAsync_WhenNameIsRepeatedInTheHouseholdOrIdInAnyHousehold_ShouldReturnConflict(
        bool reuseOtherHouseholdId,
        string expectedCode)
    {
        // Arrange
        await CreateRecipeAsync(Client, "Salad");
        var request = reuseOtherHouseholdId
            ? new CreateRecipeRequestDto(Id: OtherRecipe.Id, Name: "Stew")
            : new CreateRecipeRequestDto(Id: null, Name: "SALAD");

        // Act
        var response = await Client.PostAsJsonAsync(RecipesRoute, request, CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(CancellationToken);
        problem!.Extensions["code"]!.ToString().Should().Be(expectedCode);
    }

    private HttpClient CreateOtherMemberClient()
    {
        var client = Factory.CreateClient();
        Authenticate(client, OtherMemberEmail);
        return client;
    }

    private static async Task<RecipeDto> CreateRecipeAsync(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync(
            RecipesRoute,
            new CreateRecipeRequestDto(Id: null, Name: name),
            CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<RecipeDto>(CancellationToken))!;
    }

    private Task<Guid> GetHouseholdIdAsync(Guid recipeId)
    {
        return QueryAsync(db => db.Recipes
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => recipe.HouseholdId)
            .SingleAsync(CancellationToken));
    }
}
