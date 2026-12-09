using System.Text.Json;

namespace Happymeal.MenuPlanning.API.Dtos;

/// <summary>
/// <c>servings</c> is kept as JSON so that a value that is not an integer reaches validation, and answers the code of
/// the contract, instead of being refused while the body is read.
/// </summary>
public sealed record AddPlannedRecipeRequest(Guid? RecipeId, JsonElement? Servings);

public sealed record ChangeServingsRequest(JsonElement? Servings);

public sealed record ReplacePlannedRecipeRequest(Guid? RecipeId);
