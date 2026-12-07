namespace Happymeal.Contracts;

/// <summary>
/// The state of a recipe after a change, sent as camelCase JSON. Fields are only added.
/// </summary>
/// <param name="Version">
/// Change counter of the recipe. Ignore a message only when it is strictly lower than the one applied.
/// </param>
/// <param name="Status">One of the <see cref="RecipeChangedStatus"/> values.</param>
public sealed record RecipeChanged(
    Guid RecipeId,
    Guid HouseholdId,
    int Version,
    string Status,
    string Name,
    int? Servings,
    IReadOnlyList<string> Tags,
    IReadOnlyList<RecipeChangedIngredient> Ingredients)
{
    public const string MessageType = "recipe.changed";

    public const int SchemaVersion = 1;
}
