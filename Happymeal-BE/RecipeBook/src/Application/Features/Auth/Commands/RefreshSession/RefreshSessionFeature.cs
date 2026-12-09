using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Common.Results;

namespace Happymeal.Application.Features.Auth.Commands.RefreshSession;

/// <summary>
/// Exchanges a refresh token for a new session. The used token is invalidated (rotation), so presenting it
/// again is rejected.
/// </summary>
public static class RefreshSessionFeature
{
    public sealed record Command(string? RefreshToken) : ICommand<SessionDto>;

    public sealed class Handler(
        IHouseholdMemberRepository memberRepository,
        IAccessTokenIssuer accessTokenIssuer,
        IRefreshTokenSettings refreshTokenSettings,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider) : ICommandHandler<Command, SessionDto>
    {
        private static readonly Error InvalidRefreshToken = Error.Unauthorized(
            "The refresh token is not valid.",
            AuthErrorCodes.InvalidRefreshToken);

        public async Task<Result<SessionDto>> HandleAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(command.RefreshToken))
            {
                return AuthValidation.Required(nameof(Command.RefreshToken));
            }

            var now = timeProvider.GetUtcNow();
            var tokenHash = RefreshTokenSecret.Hash(command.RefreshToken);
            var refreshToken = await unitOfWork.RefreshTokenRepository.GetByHashAsync(tokenHash, cancellationToken);
            if (refreshToken is null || !refreshToken.IsActive(now))
            {
                return InvalidRefreshToken;
            }

            var member = await memberRepository.GetByIdAsync(refreshToken.MemberId, cancellationToken);
            if (member is null)
            {
                return Error.Forbidden("The account is not a member of the household.", AuthErrorCodes.NotMember);
            }

            refreshToken.MarkUsed(now);
            var session = await SessionIssuing.IssueAsync(
                memberRepository,
                unitOfWork,
                accessTokenIssuer,
                refreshTokenSettings,
                timeProvider,
                member,
                refreshToken.DisplayName,
                cancellationToken);

            var saved = await unitOfWork.TrySaveEntitiesAsync(cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }

            return saved.Value
                ? Result.Success(session)
                : Error.Failure("The session could not be persisted.");
        }
    }
}
