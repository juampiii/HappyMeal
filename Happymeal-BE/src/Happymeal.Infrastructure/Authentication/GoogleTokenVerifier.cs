using Google.Apis.Auth;
using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.Results;
using Microsoft.Extensions.Options;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>Verifies Google ID tokens: signature, issuer, audience, expiry and a verified email.</summary>
internal sealed class GoogleTokenVerifier(
    IGoogleJwtValidator validator,
    IOptions<GoogleAuthenticationOptions> options) : IGoogleTokenVerifier
{
    private static readonly Error InvalidToken = Error.Unauthorized(
        "The Google token is not valid.",
        AuthErrorCodes.InvalidGoogleToken);

    public async Task<Result<GoogleIdentity>> VerifyAsync(
        string idToken,
        CancellationToken cancellationToken = default)
    {
        var clientId = options.Value.ClientId;
        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException(
                $"'{GoogleAuthenticationOptions.SectionName}:{nameof(GoogleAuthenticationOptions.ClientId)}' is not configured.");
        }

        if (string.IsNullOrWhiteSpace(idToken))
        {
            return InvalidToken;
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            payload = await validator.ValidateAsync(idToken, clientId, cancellationToken);
        }
        catch (InvalidJwtException)
        {
            return InvalidToken;
        }

        if (!payload.EmailVerified || string.IsNullOrWhiteSpace(payload.Email))
        {
            return InvalidToken;
        }

        return Result.Success(new GoogleIdentity(payload.Email, payload.Name));
    }
}
