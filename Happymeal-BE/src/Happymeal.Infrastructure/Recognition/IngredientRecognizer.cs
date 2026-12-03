using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.Results;
using Happymeal.Domain;
using Microsoft.Extensions.Logging;
using Refit;
using System.Net;
using System.Text.Json;

namespace Happymeal.Infrastructure.Recognition;

/// <summary>Asks the recognizer service once, without retries, and accepts only an answer that follows the contract.</summary>
internal sealed class IngredientRecognizer(
    IRecognizerApi api,
    RecognizerAddress address,
    ILogger<IngredientRecognizer> logger) : IIngredientRecognizer
{
    /// <summary>The longest wait for the whole answer, body included.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private static readonly HashSet<string> SupportedMarks = new(StringComparer.Ordinal)
    {
        "range", "vagueAmount", "unknownUnit", "notUnderstood", "tooLong"
    };

    public async Task<Result<IReadOnlyList<RecognizedIngredientDto>>> RecognizeAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (address.BaseAddress is null)
        {
            return Unavailable($"{RecognizerServiceExtensions.BaseUrlKey} is not an absolute http or https address");
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout);

        try
        {
            using var response = await api.RecognizeAsync(new RecognizerRequest(text), deadline.Token);
            // A call cancelled by the caller says nothing about the recognizer.
            cancellationToken.ThrowIfCancellationRequested();

            if (response.StatusCode != HttpStatusCode.OK || response.Error is not null)
            {
                return Unavailable($"it answered {(int?)response.StatusCode} or did not answer", response.Error);
            }

            var lines = response.Content?.Lines;
            if (lines is null || !lines.All(IsValid))
            {
                return Unavailable("its answer does not follow the contract");
            }

            return Result.Success<IReadOnlyList<RecognizedIngredientDto>>([.. lines.Select(line => line!)]);
        }
        catch (Exception exception) when (
            !cancellationToken.IsCancellationRequested
            && exception is ApiExceptionBase or HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            return Unavailable("the call failed", exception);
        }
    }

    private static bool IsValid(RecognizedIngredientDto? line)
    {
        return line is { Text: not null }
            && line.Quantity is not <= 0
            && (line.Unit is null || UnitOfMeasure.Create(line.Unit).IsSuccess)
            && (line.Mark is null || SupportedMarks.Contains(line.Mark));
    }

    private Error Unavailable(
        string reason,
        Exception? exception = null)
    {
        logger.LogWarning(exception, "Ingredient recognition is unavailable: {Reason}.", reason);
        return Error.Unavailable("Ingredient recognition is unavailable.", RecognitionErrorCodes.Unavailable);
    }
}
