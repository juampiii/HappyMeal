using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain;
using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Infrastructure.Repositories;

internal sealed class RecipeRepository(HappymealDbContext dbContext) : IRecipeRepository
{
    public Task<Recipe?> GetAsync(Guid householdId, Guid id, CancellationToken cancellationToken = default)
    {
        return dbContext.Recipes.AsTracking()
            .FirstOrDefaultAsync(r => r.HouseholdId == householdId && r.Id == id, cancellationToken);
    }

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return dbContext.Recipes.AnyAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Recipe>> GetAllAsync(Guid householdId, CancellationToken cancellationToken = default)
    {
        return await dbContext.Recipes
            .Where(r => r.HouseholdId == householdId && !r.IsHidden)
            .AsNoTracking()
            .AsSplitQuery()
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);
    }

    public void Add(Recipe recipe)
    {
        dbContext.Recipes.Add(recipe);
    }

    public Task<bool> NameExistsAsync(Guid householdId, string name, Guid exceptId, CancellationToken cancellationToken = default)
        => dbContext.Recipes.AnyAsync(
            r => r.HouseholdId == householdId && !r.IsHidden && r.Id != exceptId && r.Name == name,
            cancellationToken);
}
