namespace Happymeal.Contracts;

/// <param name="Unit">Code of the unit of measure.</param>
public sealed record RecipePublishedIngredient(
    int Position,
    string Name,
    decimal? Quantity,
    string? Unit,
    string? Remark);
