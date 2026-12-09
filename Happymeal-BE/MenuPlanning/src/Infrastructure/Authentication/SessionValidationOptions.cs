namespace Happymeal.MenuPlanning.Infrastructure.Authentication;

/// <summary>How the service checks the sessions of the API. The address is the only thing it needs to know.</summary>
public sealed class SessionValidationOptions
{
    public const string SectionName = "Authentication";

    /// <summary>The audience of every HappyMeal access token, a fixed value of the contract of story 45.</summary>
    public const string Audience = "happymeal";

    /// <summary>The signing algorithm of every HappyMeal access token.</summary>
    public const string Algorithm = "ES256";

    /// <summary>Base address of the API. The issuer and the public key are read from its key documents.</summary>
    public string? ApiAddress { get; set; }
}
