using Happymeal.Domain;

namespace Happymeal.Application.Common.Interfaces;

public interface IRecipeRepository
{
    /// <summary>Returns a tracked recipe of the household, or null when it has none with this id, so changes and domain events are picked up by <see cref="IUnitOfWork.SaveEntitiesAsync"/>.</summary>
    Task<Recipe?> GetAsync(Guid householdId, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tells whether any household already uses this id.</summary>
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Recipe>> GetAllAsync(Guid householdId, CancellationToken cancellationToken = default);

    void Add(Recipe recipe);

    /// <summary>Tells whether another visible recipe of the household has this name.</summary>
    Task<bool> NameExistsAsync(Guid householdId, string name, Guid exceptId, CancellationToken cancellationToken = default);
}
