using Happymeal.MenuPlanning.Domain;

namespace Happymeal.MenuPlanning.Application.Common.Interfaces;

public interface IWeeklyMenuRepository
{
    /// <summary>
    /// The week of a household with its meals and planned recipes (by position), for reading; null when nothing was
    /// planned in it.
    /// </summary>
    Task<WeeklyMenu?> GetAsync(Guid householdId, DateOnly weekStart, CancellationToken cancellationToken);

    /// <summary>As <see cref="GetAsync"/>, tracked so that the changes made to it are saved by the unit of work.</summary>
    Task<WeeklyMenu?> GetForUpdateAsync(Guid householdId, DateOnly weekStart, CancellationToken cancellationToken);

    /// <summary>Starts tracking a week created by the first change. Saved by the unit of work.</summary>
    void Add(WeeklyMenu weeklyMenu);
}
