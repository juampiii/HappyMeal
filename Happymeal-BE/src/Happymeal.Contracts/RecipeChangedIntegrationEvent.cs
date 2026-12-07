using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Contracts;

/// <summary>
/// The state of a recipe after a change, sent as camelCase JSON. Fields are only added.
/// </summary>
/// <param name="Version">
/// Change counter of the recipe. Ignore a message only when it is strictly lower than the one applied.
/// </param>
/// <param name="Status">One of the <see cref="RecipeChangedStatus"/> values.</param>
public sealed record RecipeChangedIntegrationEvent(
    Guid RecipeId,
    Guid HouseholdId,
    int Version,
    string Status,
    string Name,
    int? Servings,
    IReadOnlyList<string> Tags,
    IReadOnlyList<RecipeChangedIngredient> Ingredients) : IIntegrationEvent
{
    public static string MessageType => "recipe.changed";

    public static int SchemaVersion => 1;
}
