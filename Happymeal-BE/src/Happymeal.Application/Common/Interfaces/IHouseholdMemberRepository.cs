namespace Happymeal.Application.Common.Interfaces;

public interface IHouseholdMemberRepository
{
    /// <summary>Tells whether a member has this email. The comparison ignores case.</summary>
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default);
}
