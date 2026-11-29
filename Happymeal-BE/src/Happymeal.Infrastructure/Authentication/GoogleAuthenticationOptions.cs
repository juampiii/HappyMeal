namespace Happymeal.Infrastructure.Authentication;

/// <summary>Google sign-in settings read from the <c>Authentication:Google</c> configuration section.</summary>
public sealed class GoogleAuthenticationOptions
{
    public const string SectionName = "Authentication:Google";

    /// <summary>OAuth client id of the web application. Google ID tokens must be issued for it (audience).</summary>
    public string ClientId { get; set; } = string.Empty;
}
