namespace Happymeal.MenuPlanning.Application.Common.Interfaces;

public interface IUnitOfWork
{
    /// <summary>Saves, once, what the repositories added and what changed in the tracked weeks.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
