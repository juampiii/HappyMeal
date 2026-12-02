namespace Happymeal.Infrastructure.Authentication;

/// <summary>Settings of the API's own tokens, read from the <c>Authentication:Jwt</c> configuration section.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Authentication:Jwt";

    /// <summary>
    /// EC P-256 private key, PKCS#8 DER, base64, on one line. Provide it through secret configuration, never
    /// commit it.
    /// </summary>
    public string PrivateKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "happymeal";

    public string Audience { get; set; } = "happymeal";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 90;
}
