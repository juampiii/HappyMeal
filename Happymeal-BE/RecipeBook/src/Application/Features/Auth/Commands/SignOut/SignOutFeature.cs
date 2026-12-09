using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Common.Results;

namespace Happymeal.Application.Features.Auth.Commands.SignOut;

/// <summary>Revokes a refresh token. An unknown or already revoked token is ignored.</summary>
public static class SignOutFeature
{
    public sealed record Command(string? RefreshToken) : ICommand;

    public sealed class Handler(
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider) : ICommandHandler<Command>
    {
        public async Task<Result> HandleAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(command.RefreshToken))
            {
                return AuthValidation.Required(nameof(Command.RefreshToken));
            }

            var tokenHash = RefreshTokenSecret.Hash(command.RefreshToken);
            var refreshToken = await unitOfWork.RefreshTokenRepository.GetByHashAsync(tokenHash, cancellationToken);
            if (refreshToken is null || refreshToken.RevokedOn is not null)
            {
                return Result.Success();
            }

            refreshToken.Revoke(timeProvider.GetUtcNow());

            var saved = await unitOfWork.TrySaveEntitiesAsync(cancellationToken);
            if (saved.IsFailure && saved.Error!.Code != AuthErrorCodes.InvalidRefreshToken)
            {
                return saved.Error;
            }

            // A concurrent rotation of the same token is not an error for sign-out: it stays idempotent.
            return Result.Success();
        }
    }
}
