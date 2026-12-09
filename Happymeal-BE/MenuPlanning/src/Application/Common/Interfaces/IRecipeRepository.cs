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
}
