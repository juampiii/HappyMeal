namespace Happymeal.Application.Features.Recipes;

public sealed record IngredientRecognitionDto(IReadOnlyList<RecognizedIngredientDto> Lines);

/// <summary>What was understood from one line. <see cref="Text"/> is the original line.</summary>
public sealed record RecognizedIngredientDto(
    string Text,
    decimal? Quantity,
    string? Unit,
    string? Name,
    string? Remark,
    string? Mark);
