using Happymeal.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>
/// Issues ES256 JWT access tokens with the claims <c>sub</c> (member id), <c>email</c> <c>household_id</c> and <c>household_size</c> (integer).
/// </summary>
internal sealed class AccessTokenIssuer : IAccessTokenIssuer
{
    private const string HouseholdIdClaimName = "household_id";
    private const string HouseholdSizeClaimName = "household_size";

    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly SigningCredentials _signingCredentials;
    private readonly JsonWebTokenHandler _tokenHandler = new();

    public AccessTokenIssuer(
        IOptions<JwtOptions> options,
        TimeProvider timeProvider,
        JwtSigningKey signingKey)
    {
        _options = options.Value;
        _timeProvider = timeProvider;
        _signingCredentials = new SigningCredentials(signingKey.PrivateKey, JwtSigningKey.Algorithm);
    }

    public AccessToken Issue(
        Guid memberId,
        string email,
        Guid householdId,
        int householdSize)
    {
        var now = _timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = memberId.ToString(),
                [JwtRegisteredClaimNames.Email] = email,
                [HouseholdIdClaimName] = householdId.ToString(),
                [HouseholdSizeClaimName] = householdSize
            },
            SigningCredentials = _signingCredentials
        };

        return new AccessToken(_tokenHandler.CreateToken(descriptor), expiresAt);
    }
}
