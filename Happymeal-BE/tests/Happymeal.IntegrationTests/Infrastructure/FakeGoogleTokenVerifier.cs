using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.Results;

namespace Happymeal.IntegrationTests.Infrastructure;

/// <summary>
/// Replaces the real Google verification in integration tests. A token written as
/// <c>google:email[:display name]</c> is accepted for that identity; any other token is rejected.
/// </summary>
internal sealed class FakeGoogleTokenVerifier : IGoogleTokenVerifier
{
    public const string Prefix = "google:";

    public static string TokenFor(string email, string? displayName = null)
    {
        return displayName is null ? $"{Prefix}{email}" : $"{Prefix}{email}:{displayName}";
    }

    public Task<Result<GoogleIdentity>> VerifyAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (!idToken.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return Task.FromResult<Result<GoogleIdentity>>(
                Error.Unauthorized("The Google token is not valid.", AuthErrorCodes.InvalidGoogleToken));
        }

        var parts = idToken[Prefix.Length..].Split(':', 2);
        var identity = new GoogleIdentity(parts[0], parts.Length > 1 ? parts[1] : null);
        return Task.FromResult(Result.Success(identity));
    }
}
