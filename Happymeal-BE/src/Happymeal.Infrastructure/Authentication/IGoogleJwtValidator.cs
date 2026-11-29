using Google.Apis.Auth;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>
/// Seam over <see cref="GoogleJsonWebSignature"/>, which needs network access to Google's certificates.
/// Implementations throw <see cref="InvalidJwtException"/> when the signature, issuer, audience or expiry is wrong.
/// </summary>
internal interface IGoogleJwtValidator
{
    Task<GoogleJsonWebSignature.Payload> ValidateAsync(
        string idToken,
        string audience,
        CancellationToken cancellationToken);
}

internal sealed class GoogleJwtValidator : IGoogleJwtValidator
{
    public Task<GoogleJsonWebSignature.Payload> ValidateAsync(
        string idToken,
        string audience,
        CancellationToken cancellationToken)
    {
        var settings = new GoogleJsonWebSignature.ValidationSettings
        {
            Audience = [audience]
        };

        return GoogleJsonWebSignature.ValidateAsync(idToken, settings);
    }
}
