using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Common.Interfaces;

public interface IRecipeRepository
{
    /// <summary>The available recipes of a household by name, whose name contains <paramref name="name"/> when given.</summary>
    Task<IReadOnlyList<Recipe>> GetAvailableAsync(
        Guid householdId,
        string? name,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>The copy of a recipe of the household when it can be chosen: published and not hidden; null otherwise.</summary>
    Task<Recipe?> FindAvailableAsync(Guid householdId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The copies of these recipes of the household, hidden ones included. Unknown ids are left out.</summary>
    Task<IReadOnlyList<Recipe>> GetByIdsAsync(
        Guid householdId,
        IReadOnlyCollection<Guid> recipeIds,
        CancellationToken cancellationToken);
}
