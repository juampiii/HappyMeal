using System.Net;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

/// <summary>Add, change the servings of, replace and remove planned recipes: the rules of the story.</summary>
public class PlanRecipesTests(MenuPlanningDatabaseFixture database) : MenuApiTestBase(database)
{
    [Fact]
    public async Task Add_ToAnEmptyMeal_UsesTheHouseholdSizeEvenWhenTheRecipeHasMoreServings()
    {
        // Arrange
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils", servings: 6);

        // Act
        using var response = await Api.AddResponseAsync(member, recipeId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var planned = await MenuApiHarness.ReadAsync<PlannedRecipeView>(response);
        planned.Should().BeEquivalentTo(new PlannedRecipeView(planned.Id, recipeId, "Lentils", 2, false, false));
        var otherMember = member with { };
        (await Api.GetWeekAsync(otherMember)).Meal("monday", "lunch").Should().ContainSingle()
            .Which.Should().BeEquivalentTo(planned);
        (await Api.CountStoredWeeksAsync(member)).Should().Be(1);
    }

    [Fact]
    public async Task Add_WithServings_KeepsThem()
    {
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");

        var planned = await Api.AddAsync(member, recipeId, servings: 1);

        planned.Servings.Should().Be(1);
        planned.ExceedsHouseholdSize.Should().BeFalse();
    }

    [Fact]
    public async Task Add_ASecondRecipeToTheMeal_ShowsBothInTheOrderAdded()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var main = await Api.SeedRecipeAsync(member, "Lentils");
        var side = await Api.SeedRecipeAsync(member, "Salad");
        var first = await Api.AddAsync(member, main);

        // Act
        var second = await Api.AddAsync(member, side);

        // Assert
        var week = await Api.GetWeekAsync(member);
        week.Meal("monday", "lunch").Select(item => item.Id).Should().Equal(first.Id, second.Id);
        week.Meal("monday", "lunch").Select(item => item.Name).Should().Equal("Lentils", "Salad");
        week.Meal("monday", "dinner").Should().BeEmpty();
    }

    [Fact]
    public async Task Add_ToAFutureWeek_Works()
    {
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");

        await Api.AddAsync(member, recipeId, weekStart: "2026-12-14", day: "friday", mealType: "dinner");

        var week = await Api.GetWeekAsync(member, "2026-12-14");
        week.Meal("friday", "dinner").Should().ContainSingle();
        (await Api.GetWeekAsync(member)).Meal("friday", "dinner").Should().BeEmpty();
    }

    [Fact]
    public async Task Add_ServingsAboveTheHouseholdSize_AreSavedAndFlagged()
    {
        // Arrange
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");

        // Act
        var planned = await Api.AddAsync(member, recipeId, servings: 3);

        // Assert
        planned.Servings.Should().Be(3);
        planned.ExceedsHouseholdSize.Should().BeTrue();
        var stored = (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Single();
        stored.Servings.Should().Be(3);
        stored.ExceedsHouseholdSize.Should().BeTrue();
    }

    [Fact]
    public async Task ExceedsHouseholdSize_ComparesEachPlannedRecipeOnItsOwn_AndNotTheSumOfTheMeal()
    {
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var first = await Api.SeedRecipeAsync(member, "Lentils");
        var second = await Api.SeedRecipeAsync(member, "Salad");

        await Api.AddAsync(member, first, servings: 2);
        await Api.AddAsync(member, second, servings: 2);

        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().OnlyContain(item => !item.ExceedsHouseholdSize);
    }

    [Fact]
    public async Task ExceedsHouseholdSize_FollowsTheHouseholdSizeOfTheToken()
    {
        // Arrange: the household grows from 2 to 4 members, so its next tokens say 4.
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");
        await Api.AddAsync(member, recipeId, servings: 3);

        // Act
        var week = await Api.GetWeekAsync(member with { HouseholdSize = 4 });

        // Assert
        week.HouseholdSize.Should().Be(4);
        week.Meal("monday", "lunch").Single().ExceedsHouseholdSize.Should().BeFalse();
    }

    [Fact]
    public async Task Add_TheSameRecipeInTwoMeals_ChangingOneDoesNotAffectTheOther()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");
        var monday = await Api.AddAsync(member, recipeId, servings: 2);
        var wednesday = await Api.AddAsync(member, recipeId, servings: 1, day: "wednesday", mealType: "dinner");

        // Act
        using var response = await Api.ChangeServingsResponseAsync(member, monday.Id, new { servings = 4 });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var week = await Api.GetWeekAsync(member);
        week.Meal("monday", "lunch").Single().Servings.Should().Be(4);
        week.Meal("wednesday", "dinner").Single().Should().BeEquivalentTo(wednesday);
    }

    [Fact]
    public async Task Add_TheSameRecipeTwiceInAMeal_IsRefusedAndTheExistingOneIsKept()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipeId = await Api.SeedRecipeAsync(member, "Lentils");
        var existing = await Api.AddAsync(member, recipeId, servings: 2);

        // Act
        using var response = await Api.AddResponseAsync(member, recipeId, servings: 5);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await MenuApiHarness.ReadProblemAsync(response);
        problem["code"]!.GetValue<string>().Should().Be("menu.recipeAlreadyInMeal");
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle()
            .Which.Should().BeEquivalentTo(existing);
    }

    [Fact]
    public async Task ChangeServings_IsSeenByTheOtherMember_AndKeepsTheRecipeAndPosition()
    {
        // Arrange
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var first = await Api.SeedRecipeAsync(member, "Lentils");
        var second = await Api.SeedRecipeAsync(member, "Salad");
        var planned = await Api.AddAsync(member, first);
        await Api.AddAsync(member, second);

        // Act
        using var response = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 5 });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var changed = await MenuApiHarness.ReadAsync<PlannedRecipeView>(response);
        changed.Should().BeEquivalentTo(new PlannedRecipeView(planned.Id, first, "Lentils", 5, true, false));
        var otherMember = member with { };
        var meal = (await Api.GetWeekAsync(otherMember)).Meal("monday", "lunch");
        meal.Select(item => item.Name).Should().Equal("Lentils", "Salad");
        meal[0].Servings.Should().Be(5);
    }

    [Fact]
    public async Task ChangeServings_TwiceWithTheSameValue_HasTheEffectOfOne()
    {
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));

        using var first = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 3 });
        using var second = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 3 });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle().Which.Servings.Should().Be(3);
    }

    [Fact]
    public async Task Replace_ChangesTheDish_AndKeepsTheServingsAndThePosition()
    {
        // Arrange
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        var soup = await Api.SeedRecipeAsync(member, "Soup");
        var first = await Api.AddAsync(member, lentils, servings: 3);
        var second = await Api.AddAsync(member, salad, servings: 1);

        // Act
        using var response = await Api.ReplaceResponseAsync(member, first.Id, new { recipeId = soup });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var replaced = await MenuApiHarness.ReadAsync<PlannedRecipeView>(response);
        replaced.Should().BeEquivalentTo(new PlannedRecipeView(first.Id, soup, "Soup", 3, true, false));
        var meal = (await Api.GetWeekAsync(member)).Meal("monday", "lunch");
        meal.Select(item => item.Id).Should().Equal(first.Id, second.Id);
        meal.Select(item => item.Name).Should().Equal("Soup", "Salad");
        meal[0].Servings.Should().Be(3);
    }

    [Fact]
    public async Task Replace_WithARecipeAlreadyInTheMeal_IsRefusedAndNothingChanges()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        var first = await Api.AddAsync(member, lentils);
        await Api.AddAsync(member, salad);

        // Act
        using var response = await Api.ReplaceResponseAsync(member, first.Id, new { recipeId = salad });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeAlreadyInMeal");
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Select(item => item.Name).Should().Equal("Lentils", "Salad");
    }

    [Fact]
    public async Task Replace_WithTheRecipeItAlreadyHas_IsRefused_AsDecision24Says()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var planned = await Api.AddAsync(member, lentils);

        using var response = await Api.ReplaceResponseAsync(member, planned.Id, new { recipeId = lentils });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeAlreadyInMeal");
    }

    [Fact]
    public async Task Remove_TakesThePlannedRecipeOutForBothMembers_AndARepeatedRemoveIsA404()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        var first = await Api.AddAsync(member, lentils);
        var second = await Api.AddAsync(member, salad);

        // Act
        using var removed = await Api.RemoveResponseAsync(member, first.Id);
        using var removedAgain = await Api.RemoveResponseAsync(member, first.Id);

        // Assert
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        removedAgain.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MenuApiHarness.ReadProblemAsync(removedAgain))["code"]!.GetValue<string>().Should().Be("menu.plannedRecipeNotFound");
        var otherMember = member with { };
        (await Api.GetWeekAsync(otherMember)).Meal("monday", "lunch").Should().ContainSingle().Which.Id.Should().Be(second.Id);
    }

    [Fact]
    public async Task Remove_TheLastOne_LeavesAnEmptyMealThatCanBePlannedAgain()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var planned = await Api.AddAsync(member, lentils);

        using var removed = await Api.RemoveResponseAsync(member, planned.Id);
        var again = await Api.AddAsync(member, lentils);

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle().Which.Id.Should().Be(again.Id);
    }

    [Fact]
    public async Task Write_OnAWeekThatWasNeverPlanned_ForAPlannedRecipeThatDoesNotExist_Answers404()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var unknown = Guid.CreateVersion7();

        using var change = await Api.ChangeServingsResponseAsync(member, unknown, new { servings = 2 });
        using var replace = await Api.ReplaceResponseAsync(member, unknown, new { recipeId = lentils });
        using var remove = await Api.RemoveResponseAsync(member, unknown);

        foreach (var response in new[] { change, replace, remove })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.plannedRecipeNotFound");
        }

        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Fact]
    public async Task PlannedRecipe_AddressedUnderAnotherMeal_IsNotFound()
    {
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));

        using var response = await Api.RemoveResponseAsync(member, planned.Id, mealType: "dinner");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle();
    }

    [Fact]
    public async Task PlannedRecipe_OfAnotherHousehold_IsNotFound_ForChangeReplaceAndRemove()
    {
        // Arrange
        var mine = MenuApiHarness.NewMember();
        var theirs = MenuApiHarness.NewMember();
        var myLentils = await Api.SeedRecipeAsync(mine, "Lentils");
        var theirSalad = await Api.SeedRecipeAsync(theirs, "Salad");
        var myPlanned = await Api.AddAsync(mine, myLentils, servings: 2);

        // Act: the other household uses the id of my planned recipe in the same week, day and meal.
        using var change = await Api.ChangeServingsResponseAsync(theirs, myPlanned.Id, new { servings = 9 });
        using var replace = await Api.ReplaceResponseAsync(theirs, myPlanned.Id, new { recipeId = theirSalad });
        using var remove = await Api.RemoveResponseAsync(theirs, myPlanned.Id);

        // Assert
        new[] { change, replace, remove }.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.NotFound);
        (await Api.GetWeekAsync(mine)).Meal("monday", "lunch").Should().ContainSingle()
            .Which.Should().BeEquivalentTo(myPlanned);
    }

    [Fact]
    public async Task Add_ARecipeThatDoesNotExist_Answers404RecipeNotAvailable()
    {
        var member = MenuApiHarness.NewMember();

        using var response = await Api.AddResponseAsync(member, Guid.CreateVersion7());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeNotAvailable");
        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Fact]
    public async Task Add_AHiddenRecipe_Answers404_AndTheListDoesNotOfferIt()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var hidden = await Api.SeedRecipeAsync(member, "Old stew", hidden: true);

        // Act
        using var response = await Api.AddResponseAsync(member, hidden);
        using var list = await Api.SendAsync(member, HttpMethod.Get, "/api/menus/recipes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeNotAvailable");
        (await MenuApiHarness.ReadAsync<RecipeList>(list)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task AddAndReplace_WithARecipeOfAnotherHousehold_Answer404RecipeNotAvailable()
    {
        // Arrange
        var mine = MenuApiHarness.NewMember();
        var theirs = MenuApiHarness.NewMember();
        var myLentils = await Api.SeedRecipeAsync(mine, "Lentils");
        var theirSalad = await Api.SeedRecipeAsync(theirs, "Salad");
        var planned = await Api.AddAsync(mine, myLentils);

        // Act
        using var add = await Api.AddResponseAsync(mine, theirSalad);
        using var replace = await Api.ReplaceResponseAsync(mine, planned.Id, new { recipeId = theirSalad });

        // Assert
        foreach (var response in new[] { add, replace })
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeNotAvailable");
        }

        (await Api.GetWeekAsync(mine)).Meal("monday", "lunch").Should().ContainSingle().Which.RecipeId.Should().Be(myLentils);
    }

    [Fact]
    public async Task Replace_WithAHiddenRecipe_Answers404RecipeNotAvailable()
    {
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));
        var hidden = await Api.SeedRecipeAsync(member, "Old stew", hidden: true);

        using var response = await Api.ReplaceResponseAsync(member, planned.Id, new { recipeId = hidden });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.recipeNotAvailable");
    }

    [Fact]
    public async Task ARecipeHiddenAfterBeingPlanned_StaysInTheMenuMarkedAsHidden_AndCanBeChangedOrRemoved()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var planned = await Api.AddAsync(member, lentils, servings: 2);
        await Api.HideRecipeAsync(lentils);

        // Act
        var week = await Api.GetWeekAsync(member);
        using var change = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 1 });
        using var list = await Api.SendAsync(member, HttpMethod.Get, "/api/menus/recipes");

        // Assert
        var stored = week.Meal("monday", "lunch").Should().ContainSingle().Subject;
        stored.Name.Should().Be("Lentils");
        stored.RecipeHidden.Should().BeTrue();
        change.StatusCode.Should().Be(HttpStatusCode.OK);
        (await MenuApiHarness.ReadAsync<PlannedRecipeView>(change)).RecipeHidden.Should().BeTrue();
        (await MenuApiHarness.ReadAsync<RecipeList>(list)).Items.Should().BeEmpty();
        using var remove = await Api.RemoveResponseAsync(member, planned.Id);
        remove.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Replace_AHiddenPlannedRecipe_WithAnAvailableOne_ClearsTheWarning()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        var planned = await Api.AddAsync(member, lentils);
        await Api.HideRecipeAsync(lentils);

        using var response = await Api.ReplaceResponseAsync(member, planned.Id, new { recipeId = salad });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle()
            .Which.Should().Match<PlannedRecipeView>(item => item.Name == "Salad" && !item.RecipeHidden);
    }

    [Fact]
    public async Task Get_AnsweringTheNameOfARecipeCopyThatWasRenamed_ShowsTheLastKnownName()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        await Api.AddAsync(member, lentils);

        await Api.RenameRecipeAsync(lentils, "Stewed lentils");

        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Single().Name.Should().Be("Stewed lentils");
    }

    [Fact]
    public async Task PastWeek_RefusesEveryChange_LeavesTheWeekAsItWas_AndCanBeRead()
    {
        // Arrange: plan this week, then let a week go by.
        var member = MenuApiHarness.NewMember(householdSize: 2);
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        var planned = await Api.AddAsync(member, lentils, servings: 2);
        Api.Clock.Set("2026-12-16T10:00:00Z");

        // Act
        using var add = await Api.AddResponseAsync(member, salad);
        using var change = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 5 });
        using var replace = await Api.ReplaceResponseAsync(member, planned.Id, new { recipeId = salad });
        using var remove = await Api.RemoveResponseAsync(member, planned.Id);

        // Assert
        foreach (var response in new[] { add, change, replace, remove })
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.weekReadOnly");
        }

        var week = await Api.GetWeekAsync(member);
        week.IsPast.Should().BeTrue();
        week.Meal("monday", "lunch").Should().ContainSingle().Which.Should().BeEquivalentTo(planned);
    }

    [Fact]
    public async Task PastWeek_NeverPlanned_RefusesTheFirstChange_AndIsNotCreated()
    {
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");

        using var response = await Api.AddResponseAsync(member, lentils, weekStart: "2026-11-30");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>().Should().Be("menu.weekReadOnly");
        (await Api.CountStoredWeeksAsync(member)).Should().Be(0);
    }

    [Fact]
    public async Task TheWeekThatEnds_CanStillBeChangedOnSundayNight_AndNotOnceMondayBegins()
    {
        // Arrange: Sunday 2026-12-13, 23:30 in Madrid (22:30 UTC).
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");
        var salad = await Api.SeedRecipeAsync(member, "Salad");
        Api.Clock.Set("2026-12-13T22:30:00Z");

        // Act
        using var beforeMidnight = await Api.AddResponseAsync(member, lentils);
        Api.Clock.Set("2026-12-13T23:00:30Z");
        using var afterMidnight = await Api.AddResponseAsync(member, salad);

        // Assert
        beforeMidnight.StatusCode.Should().Be(HttpStatusCode.Created);
        afterMidnight.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle();
    }
}
