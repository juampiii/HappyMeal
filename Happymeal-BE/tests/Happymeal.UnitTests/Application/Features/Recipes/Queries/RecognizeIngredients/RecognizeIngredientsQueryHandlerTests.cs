using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Recipes;
using Happymeal.Application.Features.Recipes.Queries.RecognizeIngredients;
using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.UnitTests.Application.Features.Recipes.Queries.RecognizeIngredients;

public class RecognizeIngredientsQueryHandlerTests
{
    private readonly IIngredientRecognizer _recognizer = Substitute.For<IIngredientRecognizer>();
    private readonly RecognizeIngredientsFeature.Handler _sut;

    public RecognizeIngredientsQueryHandlerTests()
    {
        _sut = new RecognizeIngredientsFeature.Handler(_recognizer);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static RecognizedIngredientDto Line(string text)
    {
        return new RecognizedIngredientDto(text, null, null, text, null, null);
    }

    private void RecognizerReturns(params RecognizedIngredientDto[] lines)
    {
        _recognizer.RecognizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<RecognizedIngredientDto>>(lines));
    }

    private Task<Result<IngredientRecognitionDto>> HandleAsync(string? text)
    {
        return _sut.HandleAsync(new RecognizeIngredientsFeature.Query(text), CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_WhenRecognizerAnswers_ShouldReturnItsLines()
    {
        // Arrange
        const string text = "sal\r\n\r\n   \npimienta\n";
        RecognizerReturns(Line("sal"), Line("pimienta"));

        // Act
        var result = await HandleAsync(text);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Lines.Should().Equal(Line("sal"), Line("pimienta"));
        await _recognizer.Received(1).RecognizeAsync(text, CancellationToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \r\n\t\n  ")]
    public async Task HandleAsync_WhenThereIsNoLine_ShouldRequireTextWithoutCallingTheRecognizer(string? text)
    {
        // Act
        var result = await HandleAsync(text);

        // Assert
        var failure = result.Error!.ValidationFailures.Should().ContainSingle().Subject;
        failure.PropertyName.Should().Be("Text");
        failure.Code.Should().Be(ValidationErrorCodes.Required);
        await _recognizer.DidNotReceiveWithAnyArgs().RecognizeAsync(default!, CancellationToken);
    }

    [Theory]
    [InlineData(101, 1, ValidationErrorCodes.MaxItems, 100)]
    [InlineData(1, 20_001, ValidationErrorCodes.MaxLength, 20_000)]
    public async Task HandleAsync_WhenALimitIsExceeded_ShouldFailWithoutCallingTheRecognizer(
        int lineCount,
        int lineLength,
        string expectedCode,
        int expectedMax)
    {
        // Arrange
        var text = string.Join('\n', Enumerable.Repeat(new string('a', lineLength), lineCount));

        // Act
        var result = await HandleAsync(text);

        // Assert
        var failure = result.Error!.ValidationFailures.Should().ContainSingle().Subject;
        failure.PropertyName.Should().Be("Text");
        failure.Code.Should().Be(expectedCode);
        failure.Parameters!["max"].Should().Be(expectedMax);
        await _recognizer.DidNotReceiveWithAnyArgs().RecognizeAsync(default!, CancellationToken);
    }

    [Fact]
    public async Task HandleAsync_WhenTextIsAtTheLimits_ShouldSucceed()
    {
        // Arrange
        // 100 non-blank lines of 199 characters, 99 line breaks and 1 more break: 20000 characters.
        var text = string.Join('\n', Enumerable.Repeat(new string('a', 199), 100)) + "\n";
        RecognizerReturns([.. Enumerable.Repeat(Line("a"), 100)]);

        // Act
        var result = await HandleAsync(text);

        // Assert
        text.Length.Should().Be(20_000);
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task HandleAsync_WhenTheNumberOfLinesDiffers_ShouldFailAsUnavailable(int answeredLines)
    {
        // Arrange
        RecognizerReturns([.. Enumerable.Repeat(Line("sal"), answeredLines)]);

        // Act
        var result = await HandleAsync("sal\npimienta");

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Unavailable);
        result.Error.Code.Should().Be(RecognitionErrorCodes.Unavailable);
    }

    [Fact]
    public async Task HandleAsync_WhenRecognizerFails_ShouldReturnItsError()
    {
        // Arrange
        var error = Error.Unavailable("Down.", RecognitionErrorCodes.Unavailable);
        _recognizer.RecognizeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<RecognizedIngredientDto>>(error));

        // Act
        var result = await HandleAsync("sal");

        // Assert
        result.Error.Should().Be(error);
    }
}
