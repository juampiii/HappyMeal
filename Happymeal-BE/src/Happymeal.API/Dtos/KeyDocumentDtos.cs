using System.Text.Json.Serialization;

namespace Happymeal.API.Dtos;

/// <summary>The part of the OIDC discovery document that a service needs to check access tokens.</summary>
public sealed record OpenIdConfigurationDto(
    [property: JsonPropertyName("issuer")] string Issuer,
    [property: JsonPropertyName("jwks_uri")] string JwksUri,
    [property: JsonPropertyName("id_token_signing_alg_values_supported")] IReadOnlyList<string> SigningAlgorithms);

/// <summary>The JSON Web Key Set with the public keys that verify access tokens.</summary>
public sealed record JsonWebKeySetDto(
    [property: JsonPropertyName("keys")] IReadOnlyList<PublicJsonWebKeyDto> Keys);

/// <summary>An EC public key. It has no member for private key material, so none can be published.</summary>
public sealed record PublicJsonWebKeyDto(
    [property: JsonPropertyName("kty")] string KeyType,
    [property: JsonPropertyName("crv")] string Curve,
    [property: JsonPropertyName("x")] string X,
    [property: JsonPropertyName("y")] string Y,
    [property: JsonPropertyName("kid")] string KeyId,
    [property: JsonPropertyName("use")] string Use,
    [property: JsonPropertyName("alg")] string Algorithm);
