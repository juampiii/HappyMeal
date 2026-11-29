using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Common.Results;
using Happymeal.Domain;

namespace Happymeal.Application.Features.Household.Queries.IsHouseholdMember;

/// <summary>Tells whether an email belongs to an authorized household member.</summary>
public static class IsHouseholdMemberFeature
{
    public sealed record Query(string? Email) : IQuery<bool>;

    public sealed class Handler(IHouseholdMemberRepository memberRepository) : IQueryHandler<Query, bool>
    {
        public async Task<Result<bool>> HandleAsync(
            Query query,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query.Email))
            {
                return Result.Success(false);
            }

            var email = HouseholdMember.NormalizeEmail(query.Email);
            var isMember = await memberRepository.ExistsByEmailAsync(email, cancellationToken);
            return Result.Success(isMember);
        }
    }
}
