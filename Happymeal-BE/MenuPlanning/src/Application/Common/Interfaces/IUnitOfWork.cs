namespace Happymeal.MenuPlanning.Application.Common.Interfaces;

/// <summary>What happened when the changes were saved.</summary>
public enum SaveOutcome
{
    Saved,

    /// <summary>
    /// Another request changed the same data first, for example it created the same week or added the same recipe to
    /// the meal. Nothing was saved and the tracked entities were discarded: load again and apply the change again.
    /// </summary>
    Conflict
}

public interface IUnitOfWork
{
    /// <summary>Saves, once, what the repositories added and what changed in the tracked weeks.</summary>
    Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken = default);
}
