using Happymeal.Domain;

namespace Happymeal.Application.Common.Interfaces;

public interface IHouseholdMemberRepository
{
    /// <summary>Tells whether a member has this email. The comparison ignores case.</summary>
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Finds the member with this email, ignoring case, or null when there is none.</summary>
    Task<HouseholdMember?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Finds the member with this id, or null when there is none.</summary>
    Task<HouseholdMember?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Counts the members of a household.</summary>
    Task<int> CountByHouseholdAsync(Guid householdId, CancellationToken cancellationToken = default);
}
