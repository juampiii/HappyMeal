using System.Net;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

/// <summary>GET /api/menus/{weekStart}: the shape of the week, who sees it and which week is past.</summary>
public class ReadWeekTests(MenuPlanningDatabaseFixture database) : MenuApiTestBase(database)
{
    private static readonly string[] Days = ["monday", "tuesday", "wednesday", "thursday", "friday"];

    [Fact]
    public async Task Get_AWeekWithNothingPlanned_HasFiveDaysEachWithLunchThenDinner_AndIsNotCreated()
    {
        // Arrange
        var member = MenuApiHarness.NewMember(householdSize: 3);

        // Act
        var week = await Api.GetWeekAsync(member);

        // Assert
        week.WeekStart.Should().Be(new DateOnly(2026, 12, 7));
        week.IsPast.Should().BeFalse();
        week.HouseholdSize.Should().Be(3);
        week.Days.Select(day => day.Day).Should().Equal(Days);
        week.Days.Select(day => day.Date).Should().Equal(
            new DateOnly(2026, 12, 7),
            new DateOnly(2026, 12, 8),
            new DateOnly(2026, 12, 9),
            new DateOnly(2026, 12, 10),
            new DateOnly(2026, 12, 11));
        week.Days.Should().AllSatisfy(day =>
        {
            day.Meals.Select(meal => meal.MealType).Should().Equal("lunch", "dinner");
            day.Meals.Should().AllSatisfy(meal => meal.PlannedRecipes.Should().BeEmpty());
        });
        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Fact]
    public async Task Get_AFutureWeek_IsNotPast()
    {
        var week = await Api.GetWeekAsync(MenuApiHarness.NewMember(), "2026-12-14");

        week.IsPast.Should().BeFalse();
    }

    [Fact]
    public async Task Get_APastWeek_CanBeReadAndIsPast()
    {
        var week = await Api.GetWeekAsync(MenuApiHarness.NewMember(), "2026-11-30");

        week.IsPast.Should().BeTrue();
        week.Days.Should().HaveCount(5);
    }

    [Fact]
    public async Task Get_AnsweredWithTheCamelCaseShapeOfTheContract()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var planned = await Api.AddAsync(member, lentils, servings: 3);

        // Act
        using var response = await Api.GetWeekResponseAsync(member, MenuApiHarness.CurrentWeek);
        var body = await MenuApiHarness.ReadProblemAsync(response);

        // Assert
        var monday = body["days"]![0]!;
        monday["day"]!.GetValue<string>().Should().Be("monday");
        monday["date"]!.GetValue<string>().Should().Be("2026-12-07");
        var item = monday["meals"]![0]!["plannedRecipes"]![0]!.AsObject();
        item.Select(property => property.Key).Should().BeEquivalentTo(
            "id",
            "recipeId",
            "name",
            "servings",
            "exceedsHouseholdSize",
            "recipeHidden");
        item["id"]!.GetValue<Guid>().Should().Be(planned.Id);
        body["weekStart"]!.GetValue<string>().Should().Be("2026-12-07");
        body["isPast"]!.GetValue<bool>().Should().BeFalse();
        body["householdSize"]!.GetValue<int>().Should().Be(2);
    }

    [Fact]
    public async Task Get_TwoMembersOfTheSameHousehold_SeeTheSameMenu()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        await Api.AddAsync(member, lentils);

        // Act: the second member has a token of their own for the same household.
        var otherMember = member with { };
        var firstView = await Api.GetWeekAsync(member);
        var secondView = await Api.GetWeekAsync(otherMember);

        // Assert
        secondView.Should().BeEquivalentTo(firstView);
        secondView.Meal("monday", "lunch").Should().ContainSingle().Which.Name.Should().Be("Lentils");
    }

    [Fact]
    public async Task Get_TwoHouseholds_DoNotSeeEachOthersMenu()
    {
        // Arrange
        var mine = MenuApiHarness.NewMember();
        var theirs = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(mine, "Lentils");
        await Api.AddAsync(mine, lentils);

        // Act
        var theirWeek = await Api.GetWeekAsync(theirs);

        // Assert
        theirWeek.Days.SelectMany(day => day.Meals).SelectMany(meal => meal.PlannedRecipes).Should().BeEmpty();
    }

    [Fact]
    public async Task GetRecipes_StillAnswersItsList_AndIsNotTakenAsAWeek()
    {
        var member = MenuApiHarness.NewMember();
        await Api.SeedRecipeAsync(member, "Lentils");
        await Api.SeedRecipeAsync(member, "Hidden stew", hidden: true);

        using var response = await Api.SendAsync(member, HttpMethod.Get, "/api/menus/recipes");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var list = await MenuApiHarness.ReadAsync<RecipeList>(response);
        list.Items.Should().ContainSingle().Which.Name.Should().Be("Lentils");
    }

    [Fact]
    public async Task Get_WithoutASession_Answers401()
    {
        using var response = await Api.GetWeekResponseAsync(null, MenuApiHarness.CurrentWeek);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_WithATokenWithoutTheHouseholdSize_Answers401()
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Get,
            $"/api/menus/{MenuApiHarness.CurrentWeek}",
            omitHouseholdSize: true);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Writes_WithATokenWithoutTheHouseholdSize_Answer401()
    {
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");

        using var response = await Api.SendAsync(
            member,
            HttpMethod.Post,
            MenuApiHarness.MealUrl(MenuApiHarness.CurrentWeek, "monday", "lunch"),
            new { recipeId },
            omitHouseholdSize: true);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Theory]
    // Monday just after midnight in Madrid (UTC+1): the new week is the current one.
    [InlineData("2026-12-06T23:00:30Z", "2026-12-07", false)]
    [InlineData("2026-12-06T23:00:30Z", "2026-11-30", true)]
    // Sunday night before midnight: still the previous week.
    [InlineData("2026-12-06T22:59:30Z", "2026-11-30", false)]
    [InlineData("2026-12-06T22:59:30Z", "2026-12-07", false)]
    // Daylight saving started on 2026-03-29: midnight of Monday is 22:00 UTC the night before.
    [InlineData("2026-03-29T21:30:00Z", "2026-03-23", false)]
    [InlineData("2026-03-29T22:30:00Z", "2026-03-23", true)]
    public async Task Get_IsPast_ChangesAtMidnightOfMondayInMadrid(string utcInstant, string weekStart, bool expected)
    {
        // Arrange
        Api.Clock.Set(utcInstant);

        // Act
        var week = await Api.GetWeekAsync(MenuApiHarness.NewMember(), weekStart);

        // Assert
        week.IsPast.Should().Be(expected);
    }

    [Fact]
    public async Task TimeZoneSetting_ChangesWhichWeekIsCurrent()
    {
        // Arrange: Sunday 23:30 UTC is already Monday in Madrid, but still Sunday in UTC.
        await using var utcApi = new MenuApiHarness(Database, "2026-12-06T23:30:00Z");
        await utcApi.StartAsync(new Dictionary<string, string?> { ["MenuPlanning:TimeZone"] = "UTC" });
        await using var defaultApi = new MenuApiHarness(Database, "2026-12-06T23:30:00Z");
        await defaultApi.StartAsync();
        var member = MenuApiHarness.NewMember();

        // Act
        var inUtc = await utcApi.GetWeekAsync(member, "2026-11-30");
        var inMadrid = await defaultApi.GetWeekAsync(member, "2026-11-30");

        // Assert
        inUtc.IsPast.Should().BeFalse();
        inMadrid.IsPast.Should().BeTrue();
    }

    [Fact]
    public async Task Startup_WithAnUnknownTimeZone_Fails()
    {
        await using var api = new MenuApiHarness(Database);

        var act = () => api.StartAsync(new Dictionary<string, string?> { ["MenuPlanning:TimeZone"] = "Nowhere/Land" });

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Nowhere/Land*");
    }
}
