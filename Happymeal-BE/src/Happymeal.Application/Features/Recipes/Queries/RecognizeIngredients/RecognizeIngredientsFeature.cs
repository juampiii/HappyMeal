using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.Application.Features.Recipes.Queries.RecognizeIngredients;

/// <summary>Reads a free text as ingredient lines for the member to review. Stores nothing.</summary>
public static class RecognizeIngredientsFeature
{
    public const int TextMaxLength = 20_000;
    public const int LinesMaxCount = 100;

    public sealed record Query(string? Text) : IQuery<IngredientRecognitionDto>;

    public sealed class Handler(IIngredientRecognizer recognizer) : IQueryHandler<Query, IngredientRecognitionDto>
    {
        public async Task<Result<IngredientRecognitionDto>> HandleAsync(
            Query query,
            CancellationToken cancellationToken = default)
        {
            var text = query.Text ?? string.Empty;
            // The recognizer splits lines the same way: at line feeds, skipping the blank ones.
            var lineCount = text.Split('\n').Count(line => !string.IsNullOrWhiteSpace(line));
            var validationError = Validate(text, lineCount).ToValidationError();
            if (validationError is not null)
            {
                return validationError;
            }

            var recognized = await recognizer.RecognizeAsync(text, cancellationToken);
            if (recognized.IsFailure)
            {
                return recognized.Error!;
            }

            // No line may be lost or added on the way.
            if (recognized.Value.Count != lineCount)
            {
                return Error.Unavailable("Ingredient recognition is unavailable.", RecognitionErrorCodes.Unavailable);
            }

            return Result.Success(new IngredientRecognitionDto(recognized.Value));
        }

        private static IEnumerable<ValidationFailure> Validate(
            string text,
            int lineCount)
        {
            if (lineCount == 0)
            {
                yield return new ValidationFailure(nameof(Query.Text), "Text is required.", ValidationErrorCodes.Required);
            }

            if (lineCount > LinesMaxCount)
            {
                yield return new ValidationFailure(nameof(Query.Text),
                    $"Text can have at most {LinesMaxCount} lines.",
                    ValidationErrorCodes.MaxItems, new Dictionary<string, object> { ["max"] = LinesMaxCount });
            }

            if (text.Length > TextMaxLength)
            {
                yield return new ValidationFailure(nameof(Query.Text),
                    $"Text must be {TextMaxLength} characters or fewer.",
                    ValidationErrorCodes.MaxLength, new Dictionary<string, object> { ["max"] = TextMaxLength });
            }
        }
    }
}
