using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.MenuPlanning.API.Mappers;
using Happymeal.MenuPlanning.Application.Features.Menus;
using Happymeal.MenuPlanning.Domain;
using System.Text.Json;

namespace Happymeal.MenuPlanning.UnitTests.Application;

public class MenuSlotTests
{
    [Fact]
    public void Parse_ReadsAMondayTheDayAndTheMeal()
    {
        var result = MenuSlot.Parse("2026-12-07", "friday", "dinner", []);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new MenuSlot(new DateOnly(2026, 12, 7), DayOfWeek.Friday, MealType.Dinner));
    }

    [Theory]
    [InlineData("2026-12-08")]
    [InlineData("2026-12-13")]
    [InlineData("2026-12-32")]
    [InlineData("07-12-2026")]
    [InlineData("2026-12-7")]
    [InlineData("")]
    [InlineData("recipes")]
    public void Parse_RefusesAWeekStartThatIsNotAMondayDate(string weekStart)
    {
        var result = MenuSlot.Parse(weekStart, "monday", "lunch", []);

        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Validation);
        result.Error.Code.Should().Be("validation.failed");
        result.Error.ValidationFailures.Should().ContainSingle()
            .Which.Should().Match<ValidationFailure>(failure =>
                failure.PropertyName == "WeekStart" && failure.Code == ValidationErrorCodes.Invalid);
    }

    [Theory]
    [InlineData("saturday", "lunch")]
    [InlineData("sunday", "dinner")]
    [InlineData("Monday", "lunch")]
    [InlineData("monday", "breakfast")]
    [InlineData("", "")]
    public void Parse_AnswersNotFoundForAnUnknownDayOrMeal(string day, string mealType)
    {
        var result = MenuSlot.Parse("2026-12-07", day, mealType, []);

        result.Error!.Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public void Parse_ReportsEveryBrokenFieldTogether()
    {
        var servings = MenuValidation.Servings(0)!;

        var result = MenuSlot.Parse("2026-12-08", "monday", "lunch", [servings]);

        result.Error!.ValidationFailures.Select(failure => failure.PropertyName)
            .Should().BeEquivalentTo("WeekStart", "Servings");
    }

    [Fact]
    public void RecipeId_IsRequiredAndNotEmpty()
    {
        MenuValidation.RecipeId(null)!.Code.Should().Be(ValidationErrorCodes.Required);
        MenuValidation.RecipeId(Guid.Empty)!.Code.Should().Be(ValidationErrorCodes.EmptyId);
        MenuValidation.RecipeId(Guid.CreateVersion7()).Should().BeNull();
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData("0", 0)]
    [InlineData("-3", -3)]
    [InlineData("1.5", 0)]
    [InlineData("\"2\"", 0)]
    [InlineData("true", 0)]
    [InlineData("3000000000", 0)]
    [InlineData("null", null)]
    public void ServingsMapper_ReadsIntegersAndTurnsAnythingElseIntoZero(string json, int? expected)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement? servings = document.RootElement.ValueKind == JsonValueKind.Null ? null : document.RootElement;

        ServingsMapper.Read(servings).Should().Be(expected);
    }

    [Fact]
    public void ServingsMapper_ReadsAnOmittedValueAsNull()
    {
        ServingsMapper.Read(null).Should().BeNull();
    }
}
