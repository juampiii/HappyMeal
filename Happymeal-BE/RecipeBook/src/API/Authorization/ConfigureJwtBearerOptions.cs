using Happymeal.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Happymeal.API.Authorization;

/// <summary>
/// Accepts only ES256 tokens that verify with the public half of the <see cref="JwtSigningKey"/> the token issuer
/// signs with.
/// </summary>
internal sealed class ConfigureJwtBearerOptions(
    IOptions<JwtOptions> jwtOptions,
    JwtSigningKey signingKey)
    : IConfigureNamedOptions<JwtBearerOptions>
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public void Configure(JwtBearerOptions options)
    {
        Configure(JwtBearerDefaults.AuthenticationScheme, options);
    }

    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != JwtBearerDefaults.AuthenticationScheme)
        {
            return;
        }

        var jwt = jwtOptions.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = ClockSkew,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey.PublicKey,
            ValidAlgorithms = [JwtSigningKey.Algorithm]
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await AuthProblemDetails.WriteUnauthenticatedAsync(context.HttpContext);
            }
        };
    }
}
