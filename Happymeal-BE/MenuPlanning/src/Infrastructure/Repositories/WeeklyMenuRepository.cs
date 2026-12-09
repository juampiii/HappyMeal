using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Repositories;

internal sealed class WeeklyMenuRepository(MenuPlanningDbContext dbContext) : IWeeklyMenuRepository
{
    public async Task<WeeklyMenu?> GetAsync(Guid householdId, DateOnly weekStart, CancellationToken cancellationToken)
    {
        return await Query(householdId, weekStart).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<WeeklyMenu?> GetForUpdateAsync(
        Guid householdId,
        DateOnly weekStart,
        CancellationToken cancellationToken)
    {
        return await Query(householdId, weekStart).AsTracking().SingleOrDefaultAsync(cancellationToken);
    }

    public void Add(WeeklyMenu weeklyMenu)
    {
        dbContext.WeeklyMenus.Add(weeklyMenu);
    }

    private IQueryable<WeeklyMenu> Query(Guid householdId, DateOnly weekStart)
    {
        return dbContext.WeeklyMenus
            .Include(menu => menu.Meals)
            .ThenInclude(meal => meal.PlannedRecipes.OrderBy(planned => planned.Position))
            .Where(menu => menu.HouseholdId == householdId && menu.WeekStart == weekStart);
    }
}
