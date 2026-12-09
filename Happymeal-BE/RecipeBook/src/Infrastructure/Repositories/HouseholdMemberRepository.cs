using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain;
using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Infrastructure.Repositories;

internal sealed class HouseholdMemberRepository(HappymealDbContext dbContext) : IHouseholdMemberRepository
{
    public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = HouseholdMember.NormalizeEmail(email);
        return dbContext.HouseholdMembers.AnyAsync(member => member.Email == normalizedEmail, cancellationToken);
    }

    public Task<HouseholdMember?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = HouseholdMember.NormalizeEmail(email);
        return dbContext.HouseholdMembers.FirstOrDefaultAsync(member => member.Email == normalizedEmail, cancellationToken);
    }

    public Task<HouseholdMember?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return dbContext.HouseholdMembers.FirstOrDefaultAsync(member => member.Id == id, cancellationToken);
    }

    public Task<int> CountByHouseholdAsync(Guid householdId, CancellationToken cancellationToken = default)
    {
        return dbContext.HouseholdMembers.CountAsync(member => member.HouseholdId == householdId, cancellationToken);
    }
}
