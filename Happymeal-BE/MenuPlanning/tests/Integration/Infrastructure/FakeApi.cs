using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>
/// The key documents of the API and the tokens it signs, as the contract of story 45 describes them. It stands for the
/// recipe book API, which this service never references.
/// </summary>
internal sealed class FakeApi : IAsyncDisposable
{
    public const string Issuer = "happymeal";
    public const string Audience = "happymeal";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsaSecurityKey _securityKey;
    private readonly string _keyId;
    private WebApplication? _app;

    public FakeApi()
    {
        _securityKey = new ECDsaSecurityKey(_key);
        _keyId = Base64UrlEncoder.Encode(_securityKey.ComputeJwkThumbprint());
        _securityKey.KeyId = _keyId;
    }

    /// <summary>Starts answering at <see cref="ApiNetwork.ApiAddress"/>.</summary>
    public async Task StartAsync(ApiNetwork network)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = Issuer,
            ["jwks_uri"] = $"{ApiNetwork.ApiAddress.ToString().TrimEnd('/')}/.well-known/jwks.json",
            ["id_token_signing_alg_values_supported"] = new[] { "ES256" }
        }));
        app.MapGet("/.well-known/jwks.json", () =>
        {
            var parameters = _key.ExportParameters(false);
            return Results.Json(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = "EC",
                        crv = "P-256",
                        x = Base64UrlEncoder.Encode(parameters.Q.X),
                        y = Base64UrlEncoder.Encode(parameters.Q.Y),
                        kid = _keyId,
                        use = "sig",
                        alg = "ES256"
                    }
                }
            });
        });
        await app.StartAsync(TestContext.Current.CancellationToken);
        _app = app;
        network.Connect(app.GetTestServer());
    }

    public async Task StopAsync(ApiNetwork network)
    {
        network.Disconnect();
        if (_app is { } app)
        {
            _app = null;
            await app.DisposeAsync();
        }
    }

    /// <summary>Signs a token with the claims of a real session. Only the arguments make it bad.</summary>
    public string CreateToken(
        int? householdSize = 2,
        Guid? householdId = null,
        string audience = Audience,
        DateTime? expiresAt = null,
        SecurityKey? signingKey = null)
    {
        var expires = expiresAt ?? DateTime.UtcNow.AddMinutes(15);
        var issuedAt = expires.AddMinutes(-15);
        var claims = new Dictionary<string, object>
        {
            ["sub"] = Guid.CreateVersion7().ToString(),
            ["email"] = "ana@example.com",
            ["household_id"] = (householdId ?? Guid.CreateVersion7()).ToString()
        };
        if (householdSize is { } size)
        {
            claims["household_size"] = size;
        }

        var key = signingKey ?? _securityKey;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expires,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha256)
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is { } app)
        {
            await app.DisposeAsync();
        }

        _key.Dispose();
    }
}
