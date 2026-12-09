using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.UnitTests.Domain;

public class WeeklyMenuTests
{
    private static readonly Guid HouseholdId = Guid.CreateVersion7();
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private static WeeklyMenu NewMenu()
    {
        return WeeklyMenu.Create(Guid.CreateVersion7(), HouseholdId, Monday);
    }

    [Fact]
    public void Create_RefusesADateThatIsNotAMonday()
    {
        var act = () => WeeklyMenu.Create(Guid.CreateVersion7(), HouseholdId, Monday.AddDays(1));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Create_StartsWithoutMeals()
    {
        var menu = NewMenu();

        menu.WeekStart.Should().Be(Monday);
        menu.HouseholdId.Should().Be(HouseholdId);
        menu.Meals.Should().BeEmpty();
    }

    [Fact]
    public void AddRecipe_CreatesTheMealAndKeepsTheServings()
    {
        var menu = NewMenu();
        var recipeId = Guid.CreateVersion7();

        var result = menu.AddRecipe(DayOfWeek.Tuesday, MealType.Dinner, recipeId, 3);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().NotBeEmpty();
        result.Value.RecipeId.Should().Be(recipeId);
        result.Value.Servings.Should().Be(3);
        var meal = menu.Meals.Should().ContainSingle().Subject;
        meal.Day.Should().Be(DayOfWeek.Tuesday);
        meal.MealType.Should().Be(MealType.Dinner);
    }

    [Fact]
    public void AddRecipe_GivesIncreasingPositionsInTheOrderAdded()
    {
        var menu = NewMenu();

        var first = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        var second = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        var third = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        menu.Meals.Single().PlannedRecipes.OrderBy(planned => planned.Position).Select(planned => planned.Id)
            .Should().Equal(first.Id, second.Id, third.Id);
        first.Position.Should().BeLessThan(second.Position);
        second.Position.Should().BeLessThan(third.Position);
    }

    [Fact]
    public void AddRecipe_GoesAfterTheRecipesThatRemainWhenOneInTheMiddleWasRemoved()
    {
        var menu = NewMenu();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2);
        var second = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        var third = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        menu.RemoveRecipe(DayOfWeek.Monday, MealType.Lunch, second.Id);

        var fourth = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        fourth.Position.Should().BeGreaterThan(third.Position);
    }

    [Fact]
    public void AddRecipe_RefusesTheSameRecipeTwiceInAMeal()
    {
        var menu = NewMenu();
        var recipeId = Guid.CreateVersion7();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 2);

        var result = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 4);

        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Conflict);
        result.Error.Code.Should().Be(MenuErrorCodes.RecipeAlreadyInMeal);
        menu.Meals.Single().PlannedRecipes.Should().ContainSingle();
    }

    [Fact]
    public void AddRecipe_AllowsTheSameRecipeInAnotherMealOrDay()
    {
        var menu = NewMenu();
        var recipeId = Guid.CreateVersion7();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, recipeId, 2);

        menu.AddRecipe(DayOfWeek.Monday, MealType.Dinner, recipeId, 2).IsSuccess.Should().BeTrue();
        menu.AddRecipe(DayOfWeek.Friday, MealType.Lunch, recipeId, 2).IsSuccess.Should().BeTrue();
        menu.Meals.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void AddRecipe_RefusesServingsBelowOne(int servings)
    {
        var menu = NewMenu();

        var result = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), servings);

        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Validation);
        result.Error.ValidationFailures.Should().ContainSingle()
            .Which.Should().Match<ValidationFailure>(failure =>
                failure.PropertyName == "Servings" && failure.Code == ValidationErrorCodes.Positive);
        menu.Meals.Should().BeEmpty();
    }

    [Fact]
    public void AddRecipe_RefusesAWeekendDay()
    {
        var menu = NewMenu();

        var act = () => menu.AddRecipe(DayOfWeek.Saturday, MealType.Lunch, Guid.CreateVersion7(), 2);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ChangeServings_UpdatesOnlyTheServings()
    {
        var menu = NewMenu();
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        var result = menu.ChangeServings(DayOfWeek.Monday, MealType.Lunch, planned.Id, 6);

        result.IsSuccess.Should().BeTrue();
        planned.Servings.Should().Be(6);
    }

    [Fact]
    public void ChangeServings_RefusesServingsBelowOneAndKeepsTheValue()
    {
        var menu = NewMenu();
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        var result = menu.ChangeServings(DayOfWeek.Monday, MealType.Lunch, planned.Id, 0);

        result.Error!.Type.Should().Be(ErrorType.Validation);
        planned.Servings.Should().Be(2);
    }

    [Fact]
    public void ChangeServings_ReportsAMissingPlannedRecipe()
    {
        var menu = NewMenu();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2);

        var result = menu.ChangeServings(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 3);

        result.Error!.Type.Should().Be(ErrorType.NotFound);
        result.Error.Code.Should().Be(MenuErrorCodes.PlannedRecipeNotFound);
    }

    [Fact]
    public void ChangeServings_DoesNotFindAPlannedRecipeOfAnotherMeal()
    {
        var menu = NewMenu();
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        var result = menu.ChangeServings(DayOfWeek.Monday, MealType.Dinner, planned.Id, 3);

        result.Error!.Code.Should().Be(MenuErrorCodes.PlannedRecipeNotFound);
    }

    [Fact]
    public void ReplaceRecipe_KeepsTheServingsAndThePosition()
    {
        var menu = NewMenu();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2);
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 5).Value;
        var position = planned.Position;
        var newRecipeId = Guid.CreateVersion7();

        var result = menu.ReplaceRecipe(DayOfWeek.Monday, MealType.Lunch, planned.Id, newRecipeId);

        result.IsSuccess.Should().BeTrue();
        planned.RecipeId.Should().Be(newRecipeId);
        planned.Servings.Should().Be(5);
        planned.Position.Should().Be(position);
        planned.Id.Should().Be(result.Value.Id);
    }

    [Fact]
    public void ReplaceRecipe_IsRefusedWhenTheRecipeIsAlreadyInTheMeal()
    {
        var menu = NewMenu();
        var other = Guid.CreateVersion7();
        menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, other, 2);
        var planned = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 3).Value;
        var original = planned.RecipeId;

        var result = menu.ReplaceRecipe(DayOfWeek.Monday, MealType.Lunch, planned.Id, other);

        result.Error!.Type.Should().Be(ErrorType.Conflict);
        result.Error.Code.Should().Be(MenuErrorCodes.RecipeAlreadyInMeal);
        planned.RecipeId.Should().Be(original);
    }

    [Fact]
    public void ReplaceRecipe_ReportsAMissingPlannedRecipe()
    {
        var menu = NewMenu();

        var result = menu.ReplaceRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), Guid.CreateVersion7());

        result.Error!.Code.Should().Be(MenuErrorCodes.PlannedRecipeNotFound);
    }

    [Fact]
    public void RemoveRecipe_RemovesOnlyThatPlannedRecipe()
    {
        var menu = NewMenu();
        var first = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;
        var second = menu.AddRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7(), 2).Value;

        var result = menu.RemoveRecipe(DayOfWeek.Monday, MealType.Lunch, first.Id);

        result.IsSuccess.Should().BeTrue();
        menu.Meals.Single().PlannedRecipes.Should().ContainSingle().Which.Id.Should().Be(second.Id);
    }

    [Fact]
    public void RemoveRecipe_ReportsAMissingPlannedRecipe()
    {
        var menu = NewMenu();

        var result = menu.RemoveRecipe(DayOfWeek.Monday, MealType.Lunch, Guid.CreateVersion7());

        result.Error!.Type.Should().Be(ErrorType.NotFound);
        result.Error.Code.Should().Be(MenuErrorCodes.PlannedRecipeNotFound);
    }
}
