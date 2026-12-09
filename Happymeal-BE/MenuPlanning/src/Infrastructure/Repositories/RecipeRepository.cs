using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Repositories;

internal sealed class RecipeRepository(MenuPlanningDbContext dbContext) : IRecipeRepository
{
    public async Task<IReadOnlyList<Recipe>> GetAvailableAsync(
        Guid householdId,
        string? name,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Recipes
            .Where(recipe => recipe.HouseholdId == householdId && !recipe.IsHidden);

        if (name is not null)
        {
            query = query.Where(recipe => EF.Functions.ILike(recipe.Name, $"%{Escape(name)}%", "\\"));
        }

        return await query
            .OrderBy(recipe => recipe.Name.ToLower())
            .ThenBy(recipe => recipe.Name)
            .ThenBy(recipe => recipe.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Makes the characters that LIKE treats as wildcards match themselves.</summary>
    private static string Escape(string text)
    {
        return text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    }
}
