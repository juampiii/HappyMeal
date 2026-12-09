using Happymeal.MenuPlanning.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace Happymeal.MenuPlanning.API.Authorization;

/// <summary>
/// Checks the sessions of the API knowing only its address: the standard bearer validation reads the discovery
/// document and the public key from there, caches them, and reads them again when it meets an unknown key. Nothing is
/// read at startup, so the service starts and answers /health while the API is down.
/// </summary>
internal sealed class ConfigureJwtBearerOptions(IOptions<SessionValidationOptions> sessionOptions)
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

        var address = new Uri(sessionOptions.Value.ApiAddress!, UriKind.Absolute);

        // The issuer and the keys come from <address>/.well-known/openid-configuration.
        options.Authority = address.ToString();
        // Services reach the API inside the server, over plain HTTP.
        options.RequireHttpsMetadata = address.Scheme == Uri.UriSchemeHttps;
        options.Audience = SessionValidationOptions.Audience;
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidAlgorithms = [SessionValidationOptions.Algorithm];
        options.TokenValidationParameters.ClockSkew = ClockSkew;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                if (context.Principal is null || !HouseholdClaims.TryRead(context.Principal, out _, out _))
                {
                    context.Fail("The token does not state the household and its size.");
                }

                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await AuthProblemDetails.WriteUnauthenticatedAsync(context.HttpContext);
            }
        };
    }
}
