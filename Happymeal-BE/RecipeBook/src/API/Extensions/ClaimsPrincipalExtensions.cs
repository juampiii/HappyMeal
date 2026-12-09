using System.Security.Claims;

namespace Happymeal.API.Extensions;

internal static class ClaimsPrincipalExtensions
{
    /// <summary>The email of the token, or null when it has none.</summary>
    public static string? FindEmail(this ClaimsPrincipal user)
    {
        return user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email);
    }
}
