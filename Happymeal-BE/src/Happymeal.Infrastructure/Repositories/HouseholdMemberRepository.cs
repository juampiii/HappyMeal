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
}
