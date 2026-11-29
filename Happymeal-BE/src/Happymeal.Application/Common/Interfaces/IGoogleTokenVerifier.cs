using Happymeal.Common.Results;

namespace Happymeal.Application.Common.Interfaces;

/// <summary>Verifies a Google ID token and returns the identity it vouches for.</summary>
public interface IGoogleTokenVerifier
{
    /// <summary>
    /// Fails with <see cref="AuthErrorCodes.InvalidGoogleToken"/> when the token is not valid for this
    /// application or its email is not verified.
    /// </summary>
    Task<Result<GoogleIdentity>> VerifyAsync(
        string idToken,
        CancellationToken cancellationToken = default);
}

/// <summary>The verified Google account of a token. <see cref="Email"/> is verified by Google.</summary>
public sealed record GoogleIdentity(
    string Email,
    string? DisplayName);
