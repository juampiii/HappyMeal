using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Infrastructure.Database;

namespace Happymeal.MenuPlanning.Infrastructure.Repositories;

internal sealed class UnitOfWork(MenuPlanningDbContext dbContext) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
