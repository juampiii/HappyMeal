using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.MenuPlanning.Infrastructure.Repositories;
using Happymeal.MenuPlanning.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.IntegrationTests.Menus;

/// <summary>Persists and reloads weeks against PostgreSQL, with the migrations applied as the migration image does.</summary>
public class WeeklyMenuPersistenceTests(MenuPlanningDatabaseFixture database)
    : IClassFixture<MenuPlanningDatabaseFixture>, IAsyncLifetime
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private MenuPlanningDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>()
            .UseNpgsql(database.ConnectionString)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        return new MenuPlanningDbContext(options);
    }

    public async ValueTask InitializeAsync()
    {
        await database.MigrateAsync();
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task PersistedWeek_IsReloadedWithItsMealsAndPlannedRecipesInOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        var recipes = new[] { Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7() };
        var menu = WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday);
        var planned = recipes.Select((id, index) =>
            menu.AddRecipe(DayOfWeek.Wednesday, MealType.Dinner, id, index + 1).Value).ToList();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipes[0], 2);

        await using (var context = CreateContext())
        {
            new WeeklyMenuRepository(context).Add(menu);
            await new UnitOfWork(context).SaveChangesAsync(cancellationToken);
        }

        await using var readContext = CreateContext();
        var loaded = await new WeeklyMenuRepository(readContext).GetAsync(householdId, Monday, cancellationToken);

        loaded.Should().NotBeNull();
        loaded.Id.Should().Be(menu.Id);
        loaded.Meals.Should().HaveCount(2);
        var dinner = loaded.Meals.Single(meal => meal.Day == DayOfWeek.Wednesday && meal.MealType == MealType.Dinner);
        dinner.PlannedRecipes.Select(item => item.Id).Should().Equal(planned.Select(item => item.Id));
        dinner.PlannedRecipes.Select(item => item.RecipeId).Should().Equal(recipes);
        dinner.PlannedRecipes.Select(item => item.Servings).Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task UnplannedWeek_IsNotFound()
    {
        await using var context = CreateContext();

        var loaded = await new WeeklyMenuRepository(context)
            .GetAsync(Guid.CreateVersion7(), Monday, TestContext.Current.CancellationToken);

        loaded.Should().BeNull();
    }

    [Fact]
    public async Task Changes_AreSavedOnATrackedWeek_AndOtherHouseholdsDoNotSeeIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        var menu = WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday);
        var first = menu.AddRecipe(DayOfWeek.Friday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        var second = menu.AddRecipe(DayOfWeek.Friday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        await using (var context = CreateContext())
        {
            new WeeklyMenuRepository(context).Add(menu);
            await context.SaveChangesAsync(cancellationToken);
        }

        var newRecipeId = Guid.CreateVersion7();
        await using (var context = CreateContext())
        {
            var tracked = await new WeeklyMenuRepository(context).GetForUpdateAsync(householdId, Monday, cancellationToken);
            tracked!.ReplaceRecipe(DayOfWeek.Friday, MealType.Lunch, first.Id, newRecipeId).IsSuccess.Should().BeTrue();
            tracked.ChangeServings(DayOfWeek.Friday, MealType.Lunch, first.Id, 7).IsSuccess.Should().BeTrue();
            tracked.RemoveRecipe(DayOfWeek.Friday, MealType.Lunch, second.Id).IsSuccess.Should().BeTrue();
            await new UnitOfWork(context).SaveChangesAsync(cancellationToken);
        }

        await using var readContext = CreateContext();
        var repository = new WeeklyMenuRepository(readContext);
        var loaded = await repository.GetAsync(householdId, Monday, cancellationToken);
        var item = loaded!.Meals.Single().PlannedRecipes.Should().ContainSingle().Subject;
        item.Id.Should().Be(first.Id);
        item.RecipeId.Should().Be(newRecipeId);
        item.Servings.Should().Be(7);
        item.Position.Should().Be(first.Position);
        (await repository.GetAsync(Guid.CreateVersion7(), Monday, cancellationToken)).Should().BeNull();
    }

    [Fact]
    public async Task SecondWeekOfTheSameHouseholdAndWeekStart_IsRejectedByTheUniqueIndex()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var householdId = Guid.CreateVersion7();
        await using (var context = CreateContext())
        {
            context.WeeklyMenus.Add(WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday));
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var duplicateContext = CreateContext();
        duplicateContext.WeeklyMenus.Add(WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday));
        var act = () => duplicateContext.SaveChangesAsync(cancellationToken);

        await act.Should().ThrowAsync<DbUpdateException>();

        // Another week of the same household, and the same week of another household, are fine.
        await using var otherContext = CreateContext();
        otherContext.WeeklyMenus.Add(WeeklyMenu.Create(Guid.CreateVersion7(), householdId, Monday.AddDays(7)));
        otherContext.WeeklyMenus.Add(WeeklyMenu.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), Monday));
        await otherContext.SaveChangesAsync(cancellationToken);
    }

    [Fact]
    public async Task SameRecipeTwiceInAMeal_IsRejectedByTheUniqueIndex_AlsoWhenTheDomainIsBypassed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var menu = WeeklyMenu.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), Monday);
        var recipeId = Guid.CreateVersion7();
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 2).Value;
        await using (var context = CreateContext())
        {
            context.WeeklyMenus.Add(menu);
            await context.SaveChangesAsync(cancellationToken);
        }

        // A concurrent writer that did not see the recipe adds it to the same meal.
        await using var concurrentContext = CreateContext();
        var meal = menu.Meals.Single();
        var duplicate = (PlannedRecipe)Activator.CreateInstance(typeof(PlannedRecipe), nonPublic: true)!;
        var entry = concurrentContext.Entry(duplicate);
        entry.Property(nameof(PlannedRecipe.Id)).CurrentValue = Guid.CreateVersion7();
        entry.Property(nameof(PlannedRecipe.MealId)).CurrentValue = meal.Id;
        entry.Property(nameof(PlannedRecipe.RecipeId)).CurrentValue = recipeId;
        entry.Property(nameof(PlannedRecipe.Servings)).CurrentValue = 1;
        entry.Property(nameof(PlannedRecipe.Position)).CurrentValue = planned.Position + 1;
        entry.State = EntityState.Added;

        var act = () => concurrentContext.SaveChangesAsync(cancellationToken);

        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
