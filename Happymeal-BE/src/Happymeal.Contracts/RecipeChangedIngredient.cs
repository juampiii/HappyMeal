namespace Happymeal.Contracts;

/// <param name="Unit">Code of the unit of measure.</param>
public sealed record RecipeChangedIngredient(
    int Position,
    string Name,
    decimal? Quantity,
    string? Unit,
    string? Remark);
