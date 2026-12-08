using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Contracts;

/// <summary>
/// A recipe is available, with its final content, sent as camelCase JSON. Fields are only added.
/// </summary>
/// <param name="Version">
/// Change counter of the recipe, shared with <see cref="RecipeHiddenIntegrationEvent"/>. Keep the highest one
/// applied of both messages and ignore a message only when it is strictly lower.
/// </param>
public sealed record RecipePublishedIntegrationEvent(
    Guid RecipeId,
    Guid HouseholdId,
    int Version,
    string Name,
    int? Servings,
    IReadOnlyList<string> Tags,
    IReadOnlyList<RecipePublishedIngredient> Ingredients) : IIntegrationEvent
{
    public static string MessageType => "recipe.published";

    public static int SchemaVersion => 1;
}
