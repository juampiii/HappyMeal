using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain;

namespace Happymeal.Application.Features.Auth;

internal static class SessionIssuing
{
    /// <summary>
    /// Creates a session for a member: an access token and a new refresh token whose hash is added to the
    /// repository. The caller saves the unit of work.
    /// </summary>
    public static async Task<SessionDto> IssueAsync(
        IHouseholdMemberRepository memberRepository,
        IUnitOfWork unitOfWork,
        IAccessTokenIssuer accessTokenIssuer,
        IRefreshTokenSettings refreshTokenSettings,
        TimeProvider timeProvider,
        HouseholdMember member,
        string? displayName,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var householdSize = await memberRepository.CountByHouseholdAsync(member.HouseholdId, cancellationToken);
        var accessToken = accessTokenIssuer.Issue(member.Id, member.Email, member.HouseholdId, householdSize);

        var rawRefreshToken = RefreshTokenSecret.Generate();
        var refreshTokenExpiresAt = now.Add(refreshTokenSettings.Lifetime);
        var refreshToken = RefreshToken.Issue(
            Guid.CreateVersion7(),
            member.Id,
            RefreshTokenSecret.Hash(rawRefreshToken),
            displayName,
            refreshTokenExpiresAt);
        unitOfWork.RefreshTokenRepository.Add(refreshToken);

        return new SessionDto(
            AccessToken: accessToken.Value,
            AccessTokenExpiresAt: accessToken.ExpiresAt,
            RefreshToken: rawRefreshToken,
            RefreshTokenExpiresAt: refreshTokenExpiresAt,
            Member: new SessionMemberDto(member.Email, refreshToken.DisplayName));
    }
}
