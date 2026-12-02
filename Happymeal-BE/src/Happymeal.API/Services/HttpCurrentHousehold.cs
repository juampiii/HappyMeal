using Happymeal.API.Extensions;
using Happymeal.Application.Common.Interfaces;

namespace Happymeal.API.Services;

/// <summary>Reads the household from the member record of the caller, found by the email of the token.</summary>
internal sealed class HttpCurrentHousehold(
    IHttpContextAccessor httpContextAccessor,
    IHouseholdMemberRepository memberRepository) : ICurrentHousehold
{
    public async Task<Guid> GetIdAsync(CancellationToken cancellationToken = default)
    {
        var email = httpContextAccessor.HttpContext?.User.FindEmail();
        var member = string.IsNullOrWhiteSpace(email)
            ? null
            : await memberRepository.GetByEmailAsync(email, cancellationToken);

        return member?.HouseholdId
            ?? throw new InvalidOperationException("The current user is not a household member.");
    }
}
