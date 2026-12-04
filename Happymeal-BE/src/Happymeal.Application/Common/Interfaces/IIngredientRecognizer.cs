using Happymeal.Application.Features.Recipes;
using Happymeal.Common.Results;

namespace Happymeal.Application.Common.Interfaces;

/// <summary>Reads free text as ingredient lines.</summary>
public interface IIngredientRecognizer
{
    /// <summary>
    /// Returns what was understood from the non-blank lines of <paramref name="text"/>, in order.
    /// Fails with <see cref="RecognitionErrorCodes.Unavailable"/> when the recognizer does not give a usable answer.
    /// </summary>
    Task<Result<IReadOnlyList<RecognizedIngredientDto>>> RecognizeAsync(
        string text,
        CancellationToken cancellationToken = default);
}
