using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Common.Results;

namespace Happymeal.Application.Features.Auth.Commands.ExchangeGoogleToken;

/// <summary>Signs a household member in with a Google ID token and starts a session.</summary>
public static class ExchangeGoogleTokenFeature
{
    public sealed record Command(string? IdToken) : ICommand<SessionDto>;

    public sealed class Handler(
        IGoogleTokenVerifier googleTokenVerifier,
        IHouseholdMemberRepository memberRepository,
        IAccessTokenIssuer accessTokenIssuer,
        IRefreshTokenSettings refreshTokenSettings,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider) : ICommandHandler<Command, SessionDto>
    {
        public async Task<Result<SessionDto>> HandleAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(command.IdToken))
            {
                return AuthValidation.Required(nameof(Command.IdToken));
            }

            var identity = await googleTokenVerifier.VerifyAsync(command.IdToken, cancellationToken);
            if (identity.IsFailure)
            {
                return identity.Error!;
            }

            var member = await memberRepository.GetByEmailAsync(identity.Value.Email, cancellationToken);
            if (member is null)
            {
                return Error.Forbidden("The account is not a member of the household.", AuthErrorCodes.NotMember);
            }

            var session = await SessionIssuing.IssueAsync(
                memberRepository,
                unitOfWork,
                accessTokenIssuer,
                refreshTokenSettings,
                timeProvider,
                member,
                identity.Value.DisplayName,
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
