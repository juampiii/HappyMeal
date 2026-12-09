using Happymeal.API.Dtos;
using Happymeal.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Happymeal.API.Controllers;

/// <summary>
/// Publishes what another service needs to check access tokens without being able to create them. The paths are
/// outside <c>/api</c>, so the public web proxy does not forward them.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(".well-known")]
public sealed class KeyDocumentsController(
    IOptions<JwtOptions> jwtOptions,
    JwtSigningKey signingKey) : ControllerBase
{
    private const string KeySetPath = "jwks.json";

    /// <summary>The OIDC discovery document: the issuer of the tokens and where the public keys are.</summary>
    [HttpGet("openid-configuration")]
    [ProducesResponseType<OpenIdConfigurationDto>(StatusCodes.Status200OK)]
    public IActionResult GetOpenIdConfiguration()
    {
        // Built from the request, so a service only needs the address it already uses to reach the API.
        var keySetUri = $"{Request.Scheme}://{Request.Host.ToUriComponent()}/.well-known/{KeySetPath}";

        return Ok(new OpenIdConfigurationDto(
            jwtOptions.Value.Issuer,
            keySetUri,
            [JwtSigningKey.Algorithm]));
    }

    /// <summary>The public key that verifies the tokens. Only the current key is listed.</summary>
    [HttpGet(KeySetPath)]
    [ProducesResponseType<JsonWebKeySetDto>(StatusCodes.Status200OK)]
    public IActionResult GetKeySet()
    {
        var publicKey = new PublicJsonWebKeyDto(
            KeyType: "EC",
            Curve: "P-256",
            X: signingKey.X,
            Y: signingKey.Y,
            KeyId: signingKey.KeyId,
            Use: "sig",
            Algorithm: JwtSigningKey.Algorithm);

        return Ok(new JsonWebKeySetDto([publicKey]));
    }
}
