using System.Net;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.MenuPlanning.Infrastructure.Repositories;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

/// <summary>Two members acting on the same week at the same time.</summary>
public class ConcurrencyTests(MenuPlanningDatabaseFixture database) : MenuApiTestBase(database)
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private MenuPlanningDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>()
            .UseNpgsql(Database.ConnectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        return new MenuPlanningDbContext(options);
    }

    [Fact]
    public async Task ConcurrentAddsOfTheSameRecipeToAMeal_PlanItOnce_AndTheOthersAreDuplicates()
    {
        // Arrange: a new week, so the first writes race for the week as well.
        var member = MenuApiHarness.NewMember();
        var lentils = await Api.SeedRecipeAsync(member, "Lentils");

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Api.AddResponseAsync(member, lentils)));

        // Assert
        try
        {
            responses.Count(response => response.StatusCode == HttpStatusCode.Created).Should().Be(1);
            var others = responses.Where(response => response.StatusCode != HttpStatusCode.Created).ToList();
            others.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.Conflict);
            foreach (var response in others)
            {
                (await MenuApiHarness.ReadProblemAsync(response))["code"]!.GetValue<string>()
                    .Should().Be("menu.recipeAlreadyInMeal");
            }

            (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().ContainSingle();
            (await Api.CountStoredWeeksAsync(member)).Should().Be(1);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ConcurrentFirstWritesOfDifferentRecipesToANewWeek_AllSucceed_OnOneWeek()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var recipes = new List<Guid>();
        for (var number = 0; number < 6; number++)
        {
            recipes.Add(await Api.SeedRecipeAsync(member, $"Recipe {number}"));
        }

        // Act: different meals and the same meal at once.
        var responses = await Task.WhenAll(recipes.Select((recipeId, index) =>
            Api.AddResponseAsync(member, recipeId, day: index % 2 == 0 ? "monday" : "tuesday")));

        // Assert
        try
        {
            responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.Created);
            var week = await Api.GetWeekAsync(member);
            (week.Meal("monday", "lunch").Count + week.Meal("tuesday", "lunch").Count).Should().Be(6);
            (await Api.CountStoredWeeksAsync(member)).Should().Be(1);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task TwoMembersChangingTheServingsOfTheSamePlannedRecipe_LastSavedWins_AndBothReadIt()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"), servings: 2);
        var otherMember = member with { };

        // Act
        using var first = await Api.ChangeServingsResponseAsync(member, planned.Id, new { servings = 3 });
        using var second = await Api.ChangeServingsResponseAsync(otherMember, planned.Id, new { servings = 4 });

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Single().Servings.Should().Be(4);
        (await Api.GetWeekAsync(otherMember)).Meal("monday", "lunch").Single().Servings.Should().Be(4);
    }

    [Fact]
    public async Task ConcurrentRemovesOfTheSamePlannedRecipe_OneSucceeds_TheOthersAre404()
    {
        // Arrange
        var member = MenuApiHarness.NewMember();
        var planned = await Api.AddAsync(member, await Api.SeedRecipeAsync(member, "Lentils"));

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Api.RemoveResponseAsync(member, planned.Id)));

        // Assert
        try
        {
            responses.Count(response => response.StatusCode == HttpStatusCode.NoContent).Should().Be(1);
            responses.Where(response => response.StatusCode != HttpStatusCode.NoContent)
                .Should().OnlyContain(response => response.StatusCode == HttpStatusCode.NotFound);
            (await Api.GetWeekAsync(member)).Meal("monday", "lunch").Should().BeEmpty();
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task UnitOfWork_ReportsAConflict_WhenTheSameRecipeWasAddedToTheMealByAnotherContext()
    {
        // Arrange: both contexts loaded the meal before either added the recipe.
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        var recipeId = Guid.CreateVersion7();
        var seed = WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday);
        seed.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2);
        await using (var context = CreateContext())
        {
            context.WeeklyMenus.Add(seed);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();
        var firstMenu = await new WeeklyMenuRepository(firstContext).GetForUpdateAsync(householdId, Monday, cancellationToken);
        var secondMenu = await new WeeklyMenuRepository(secondContext).GetForUpdateAsync(householdId, Monday, cancellationToken);
        firstMenu!.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 2).IsSuccess.Should().BeTrue();
        secondMenu!.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 3).IsSuccess.Should().BeTrue();

        // Act
        var first = await new UnitOfWork(firstContext).SaveChangesAsync(cancellationToken);
        var second = await new UnitOfWork(secondContext).SaveChangesAsync(cancellationToken);

        // Assert
        first.Should().Be(SaveOutcome.Saved);
        second.Should().Be(SaveOutcome.Conflict);
        secondContext.ChangeTracker.Entries().Should().BeEmpty();
        await using var readContext = CreateContext();
        var stored = await new WeeklyMenuRepository(readContext).GetAsync(householdId, Monday, cancellationToken);
        stored!.Meals.Single().PlannedRecipes.Count(planned => planned.RecipeId == recipeId).Should().Be(1);
    }

    [Fact]
    public async Task UnitOfWork_ReportsAConflict_WhenTheSameWeekWasCreatedByAnotherContext()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();
        new WeeklyMenuRepository(firstContext).Add(WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday));
        new WeeklyMenuRepository(secondContext).Add(WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday));

        // Act
        var first = await new UnitOfWork(firstContext).SaveChangesAsync(cancellationToken);
        var second = await new UnitOfWork(secondContext).SaveChangesAsync(cancellationToken);

        // Assert
        first.Should().Be(SaveOutcome.Saved);
        second.Should().Be(SaveOutcome.Conflict);
    }

    [Fact]
    public async Task UnitOfWork_ReportsAConflict_WhenThePlannedRecipeWasDeletedByAnotherContext()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        var seed = WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday);
        var planned = seed.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        await using (var context = CreateContext())
        {
            context.WeeklyMenus.Add(seed);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();
        var firstMenu = await new WeeklyMenuRepository(firstContext).GetForUpdateAsync(householdId, Monday, cancellationToken);
        var secondMenu = await new WeeklyMenuRepository(secondContext).GetForUpdateAsync(householdId, Monday, cancellationToken);
        firstMenu!.RemoveRecipe(DayOfWeek.Monday, MealType.Lunch, planned.Id).IsSuccess.Should().BeTrue();
        secondMenu!.RemoveRecipe(DayOfWeek.Monday, MealType.Lunch, planned.Id).IsSuccess.Should().BeTrue();

        // Act
        var first = await new UnitOfWork(firstContext).SaveChangesAsync(cancellationToken);
        var second = await new UnitOfWork(secondContext).SaveChangesAsync(cancellationToken);

        // Assert
        first.Should().Be(SaveOutcome.Saved);
        second.Should().Be(SaveOutcome.Conflict);
    }
}
