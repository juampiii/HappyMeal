using System.Net;
using System.Text.Json.Nodes;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

/// <summary>Bad input answers 400 or 404 with the codes of the contract, never 500, and changes nothing.</summary>
public class ValidationTests(MenuPlanningDatabaseFixture database) : MenuApiTestBase(database)
{
    private const string Week = MenuApiHarness.CurrentWeek;

    private static JsonArray Rules(JsonObject problem, string field)
    {
        problem["code"]!.GetValue<string>().Should().Be("validation.failed");
        return problem["validationErrors"]![field]!.AsArray();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("\"two\"")]
    [InlineData("true")]
    [InlineData("3000000000")]
    public async Task Add_WithServingsBelowOneOrNotAnInteger_Answers400_AndSavesNothing(string servings)
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");

        // Act
        using var response = await Api.SendAsync(
            member,
            HttpMethod.Post,
            MenuApiHarness.MealUrl(Week, "monday", "lunch"),
            rawBody: $$"""{ "recipeId": "{{recipeId}}", "servings": {{servings}} }""");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await MenuApiHarness.ReadProblemAsync(response);
        var rule = Rules(problem, "servings").Should().ContainSingle().Subject!;
        rule["code"]!.GetValue<string>().Should().Be("validation.positive");
        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-4")]
    [InlineData("2.5")]
    [InlineData("\"3\"")]
    [InlineData("null")]
    public async Task ChangeServings_WithServingsBelowOneOrNotAnInteger_Answers400_AndKeepsTheOldValue(string servings)
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"), servings: 2);

        // Act
        using var response = await Api.SendAsync(
            member,
            HttpMethod.Put,
            $"{MenuApiHarness.MealUrl(Week, "monday", "lunch")}/{planned.Id}",
            rawBody: $$"""{ "servings": {{servings}} }""");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await MenuApiHarness.ReadProblemAsync(response);
        Rules(problem, "servings")[0]!["code"]!.GetValue<string>().Should().Be("validation.positive");
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Single().Servings.Should().Be(2);
    }

    [Fact]
    public async Task ChangeServings_WithoutServings_Answers400()
    {
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Put,
            $"{MenuApiHarness.MealUrl(Week, "monday", "lunch")}/{planned.Id}",
            rawBody: "{}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Add_WithoutRecipeId_Answers400Required()
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Post,
            MenuApiHarness.MealUrl(Week, "monday", "lunch"),
            rawBody: """{ "servings": 2 }""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Rules(await MenuApiHarness.ReadProblemAsync(response), "recipeId")[0]!["code"]!.GetValue<string>()
            .Should().Be("validation.required");
    }

    [Fact]
    public async Task AddAndReplace_WithAnEmptyRecipeId_Answer400EmptyId()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));
        var body = new { recipeId = Guid.Empty };

        // Act
        using var add = await Api.SendAsync(member, HttpMethod.Post, MenuApiHarness.MealUrl(Week, "monday", "dinner"), body);
        using var replace = await Api.ReplaceResponseAsync(member, planned.Id, body);

        // Assert
        foreach (var response in new[] { add, replace })
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            Rules(await MenuApiHarness.ReadProblemAsync(response), "recipeId")[0]!["code"]!.GetValue<string>()
                .Should().Be("validation.emptyId");
        }
    }

    [Fact]
    public async Task Replace_WithoutRecipeId_Answers400Required()
    {
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));

        using var response = await Api.ReplaceResponseAsync(member, planned.Id, new { });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Rules(await MenuApiHarness.ReadProblemAsync(response), "recipeId")[0]!["code"]!.GetValue<string>()
            .Should().Be("validation.required");
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("""{ "recipeId": "not-a-uuid" }""")]
    public async Task Add_WithABodyThatCannotBeRead_Answers400WithACode(string body)
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Post,
            MenuApiHarness.MealUrl(Week, "monday", "lunch"),
            rawBody: body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("request.invalid");
    }

    [Theory]
    [InlineData("2026-12-08")]
    [InlineData("2026-12-13")]
    [InlineData("not-a-date")]
    [InlineData("2026-13-01")]
    [InlineData("07-12-2026")]
    public async Task EveryRoute_WithAWeekStartThatIsNotAMondayDate_Answers400WeekStartInvalid(string weekStart)
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");
        var plannedId = Guid.CreateVersion7();

        // Act
        var responses = new[]
        {
            await Api.GetWeekResponseAsync(member, weekStart),
            await Api.AddResponseAsync(member, recipeId, weekStart: weekStart),
            await Api.ChangeServingsResponseAsync(member, plannedId, new { servings = 2 }, weekStart),
            await Api.ReplaceResponseAsync(member, plannedId, new { recipeId }, weekStart),
            await Api.RemoveResponseAsync(member, plannedId, weekStart)
        };

        // Assert
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                Rules(await MenuApiHarness.ReadProblemAsync(response), "weekStart")[0]!["code"]!.GetValue<string>()
                    .Should().Be("validation.invalid");
            }
        }

        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Theory]
    [InlineData("saturday", "lunch")]
    [InlineData("sunday", "dinner")]
    [InlineData("funday", "lunch")]
    [InlineData("monday", "breakfast")]
    public async Task EveryRoute_WithAnUnknownDayOrMeal_Answers404(string day, string mealType)
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");
        var plannedId = Guid.CreateVersion7();

        // Act
        var responses = new[]
        {
            await Api.AddResponseAsync(member, recipeId, day: day, mealType: mealType),
            await Api.ChangeServingsResponseAsync(member, plannedId, new { servings = 2 }, day: day, mealType: mealType),
            await Api.ReplaceResponseAsync(member, plannedId, new { recipeId }, day: day, mealType: mealType),
            await Api.RemoveResponseAsync(member, plannedId, day: day, mealType: mealType)
        };

        // Assert
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            }
        }

        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Fact]
    public async Task PlannedRecipeId_ThatIsNotAUuid_Answers404()
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Delete,
            $"{MenuApiHarness.MealUrl(Week, "monday", "lunch")}/not-a-uuid");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Add_WithEveryFieldBroken_ReportsThemAllTogether()
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Post,
            MenuApiHarness.MealUrl("2026-12-08", "monday", "lunch"),
            rawBody: """{ "servings": 0 }""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await MenuApiHarness.ReadProblemAsync(response))["validationErrors"]!.AsObject();
        errors.Select(field => field.Key).Should().BeEquivalentTo("weekStart", "recipeId", "servings");
    }
}
