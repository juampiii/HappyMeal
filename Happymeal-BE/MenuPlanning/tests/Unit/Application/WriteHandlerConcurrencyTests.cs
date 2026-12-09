using Happymeal.MenuPlanning.Application.Common;
using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.AddPlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.RemovePlannedRecipe;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.UnitTests.Application;

/// <summary>What the handlers do when the save finds that another request wrote first.</summary>
public class WriteHandlerConcurrencyTests
{
    private const string Monday = "2026-12-07";

    private static readonly Guid HouseholdId = Guid.CreateVersion7();

    private readonly Weeks _weeks = new();
    private readonly Recipes _recipes = new();
    private readonly Guid _recipeId;

    public WriteHandlerConcurrencyTests()
    {
        _recipeId = Guid.CreateVersion7();
        _recipes.Add(Recipe.CreatePublished(_recipeId, HouseholdId, 1, "Lentils", 4));
    }

    private AddPlannedRecipeFeature.Handler AddHandler(Saves saves)
    {
        return new AddPlannedRecipeFeature.Handler(_weeks, _recipes, saves, new Household(), CalendarOnWednesday());
    }

    private static MenuCalendar CalendarOnWednesday()
    {
        return new MenuCalendar(
            new FixedTimeProvider(DateTimeOffset.Parse("2026-12-09T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture)),
            TimeZoneInfo.FindSystemTimeZoneById(MenuCalendar.DefaultTimeZoneId));
    }

    private static AddPlannedRecipeFeature.Command AddCommand(Guid recipeId)
    {
        return new AddPlannedRecipeFeature.Command(Monday, "monday", "lunch", recipeId, null);
    }

    [Fact]
    public async Task Add_AfterAFirstWriteCollision_LoadsTheWeekAgainAndSucceeds()
    {
        // Arrange: another request creates the week while this one is saving its own new week.
        var saves = new Saves(_weeks, SaveOutcome.Conflict, SaveOutcome.Saved)
        {
            WhenConflict = () => _weeks.Stored = WeeklyMenu.Create(Guid.CreateVersion7(), HouseholdId, new DateOnly(2026, 12, 7))
        };

        // Act
        var result = await AddHandler(saves).HandleAsync(AddCommand(_recipeId), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        saves.Calls.Should().Be(2);
        _weeks.Stored!.Meals.Single().PlannedRecipes.Should().ContainSingle().Which.RecipeId.Should().Be(_recipeId);
    }

    [Fact]
    public async Task Add_WhenTheSameRecipeWasAddedMeanwhile_AnswersRecipeAlreadyInMeal_AndKeepsTheOtherOne()
    {
        // Arrange: another request adds the same recipe to the same meal before this save.
        var other = WeeklyMenu.Create(Guid.CreateVersion7(), HouseholdId, new DateOnly(2026, 12, 7));
        var existing = other.AddRecipe(DayOfWeek.Monday, MealType.Lunch, _recipeId, 2).Value;
        var saves = new Saves(_weeks, SaveOutcome.Conflict) { WhenConflict = () => _weeks.Stored = other };

        // Act
        var result = await AddHandler(saves).HandleAsync(AddCommand(_recipeId), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Code.Should().Be(MenuErrorCodes.RecipeAlreadyInMeal);
        saves.Calls.Should().Be(1);
        other.Meals.Single().PlannedRecipes.Should().ContainSingle().Which.Id.Should().Be(existing.Id);
    }

    [Fact]
    public async Task Add_WhenEverySaveCollides_AnswersRecipeAlreadyInMeal_AfterFiveAttempts()
    {
        var saves = new Saves(_weeks, Enumerable.Repeat(SaveOutcome.Conflict, 5).ToArray());

        var result = await AddHandler(saves).HandleAsync(AddCommand(_recipeId), TestContext.Current.CancellationToken);

        result.Error!.Code.Should().Be(MenuErrorCodes.RecipeAlreadyInMeal);
        saves.Calls.Should().Be(5);
    }

    [Fact]
    public async Task Remove_WhenAnotherRequestRemovedItFirst_AnswersPlannedRecipeNotFound()
    {
        // Arrange: the row is already gone when the delete is saved.
        var menu = WeeklyMenu.Create(Guid.CreateVersion7(), HouseholdId, new DateOnly(2026, 12, 7));
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, _recipeId, 2).Value;
        _weeks.Stored = menu;
        var saves = new Saves(_weeks, SaveOutcome.Conflict)
        {
            WhenConflict = () => _weeks.Stored = WeeklyMenu.Create(menu.Id, HouseholdId, new DateOnly(2026, 12, 7))
        };
        var handler = new RemovePlannedRecipeFeature.Handler(_weeks, saves, new Household(), CalendarOnWednesday());

        // Act
        var result = await handler.HandleAsync(
            new RemovePlannedRecipeFeature.Command(Monday, "monday", "lunch", planned.Id),
            TestContext.Current.CancellationToken);

        // Assert
        result.Error!.Code.Should().Be(MenuErrorCodes.PlannedRecipeNotFound);
    }

    private sealed class Household : ICurrentHousehold
    {
        public Guid Id => HouseholdId;

        public int Size => 2;
    }

    private sealed class Weeks : IWeeklyMenuRepository
    {
        public WeeklyMenu? Stored { get; set; }

        public Task<WeeklyMenu?> GetAsync(Guid householdId, DateOnly weekStart, CancellationToken cancellationToken)
        {
            return Task.FromResult(Stored);
        }

        public Task<WeeklyMenu?> GetForUpdateAsync(Guid householdId, DateOnly weekStart, CancellationToken cancellationToken)
        {
            return Task.FromResult(Stored);
        }

        public void Add(WeeklyMenu weeklyMenu)
        {
            // A week that is only added is not stored until the save succeeds.
            Pending = weeklyMenu;
        }

        public WeeklyMenu? Pending { get; private set; }

        public void CommitPending()
        {
            Stored ??= Pending;
        }
    }

    private sealed class Recipes : IRecipeRepository
    {
        private readonly List<Recipe> _recipes = [];

        public void Add(Recipe recipe)
        {
            _recipes.Add(recipe);
        }

        public Task<IReadOnlyList<Recipe>> GetAvailableAsync(Guid householdId, string? name, int limit, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<Recipe>>([.. _recipes]);
        }

        public Task<Recipe?> FindAvailableAsync(Guid householdId, Guid recipeId, CancellationToken cancellationToken)
        {
            return Task.FromResult(_recipes.FirstOrDefault(recipe => recipe.Id == recipeId && !recipe.IsHidden));
        }

        public Task<IReadOnlyList<Recipe>> GetByIdsAsync(Guid householdId, IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<Recipe>>([.. _recipes.Where(recipe => recipeIds.Contains(recipe.Id))]);
        }
    }

    private sealed class Saves(Weeks weeks, params SaveOutcome[] outcomes) : IUnitOfWork
    {
        private readonly Queue<SaveOutcome> _outcomes = new(outcomes);

        public int Calls { get; private set; }

        /// <summary>What another request does to the database before this save is refused.</summary>
        public Action? WhenConflict { get; init; }

        public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            var outcome = _outcomes.Dequeue();
            if (outcome == SaveOutcome.Conflict)
            {
                WhenConflict?.Invoke();
            }
            else
            {
                weeks.CommitPending();
            }

            return Task.FromResult(outcome);
        }
    }
}
