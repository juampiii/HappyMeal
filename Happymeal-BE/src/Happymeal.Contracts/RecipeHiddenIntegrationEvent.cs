using Happymeal.Common.IntegrationEvents;

namespace Happymeal.Contracts;

/// <summary>
/// A published recipe is no longer available, sent as camelCase JSON. Fields are only added. It can arrive
/// before the <see cref="RecipePublishedIntegrationEvent"/> of the same recipe.
/// </summary>
/// <param name="Version">
/// Change counter of the recipe, shared with <see cref="RecipePublishedIntegrationEvent"/>. Keep the highest one
/// applied of both messages and ignore a message only when it is strictly lower.
/// </param>
public sealed record RecipeHiddenIntegrationEvent(
    Guid RecipeId,
    Guid HouseholdId,
    int Version) : IIntegrationEvent
{
    public static string MessageType => "recipe.hidden";

    public static int SchemaVersion => 1;
}
