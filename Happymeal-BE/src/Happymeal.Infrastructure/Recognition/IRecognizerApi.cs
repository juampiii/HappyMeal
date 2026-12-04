using Happymeal.Application.Features.Recipes;
using Refit;

namespace Happymeal.Infrastructure.Recognition;

/// <summary>HTTP contract of the recognizer service.</summary>
internal interface IRecognizerApi
{
    [Post("/recognize")]
    Task<IApiResponse<RecognizerResponse>> RecognizeAsync(
        [Body] RecognizerRequest request,
        CancellationToken cancellationToken);
}

internal sealed record RecognizerRequest(string Text);

/// <summary>The body as received: nothing in it is trusted before it is checked.</summary>
internal sealed record RecognizerResponse(IReadOnlyList<RecognizedIngredientDto?>? Lines);
