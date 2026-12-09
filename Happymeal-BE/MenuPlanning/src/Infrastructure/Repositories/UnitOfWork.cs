using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Happymeal.MenuPlanning.Infrastructure.Repositories;

internal sealed class UnitOfWork(MenuPlanningDbContext dbContext) : IUnitOfWork
{
    public async Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);

            return SaveOutcome.Saved;
        }
        catch (DbUpdateException exception) when (IsCollision(exception))
        {
            // What was tracked no longer matches the database: the caller loads it again.
            dbContext.ChangeTracker.Clear();

            return SaveOutcome.Conflict;
        }
    }

    /// <summary>
    /// The unique index of a week or of a recipe in a meal, or a row that another request deleted first. Any other
    /// failure to save is not a collision and is not hidden.
    /// </summary>
    private static bool IsCollision(DbUpdateException exception)
    {
        return exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
    }
}
