using Happymeal.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Happymeal.API.Authorization;

/// <summary>Writes the authentication and authorization outcomes in the API's ProblemDetails contract.</summary>
internal static class AuthProblemDetails
{
    public static Task WriteUnauthenticatedAsync(HttpContext httpContext)
    {
        httpContext.Response.Headers.WWWAuthenticate = "Bearer";
        return WriteAsync(
            httpContext,
            StatusCodes.Status401Unauthorized,
            AuthErrorCodes.Unauthenticated,
            "A valid access token is required.");
    }

    public static Task WriteNotMemberAsync(HttpContext httpContext)
    {
        return WriteAsync(
            httpContext,
            StatusCodes.Status403Forbidden,
            AuthErrorCodes.NotMember,
            "The account is not a member of the household.");
    }

    private static async Task WriteAsync(HttpContext httpContext, int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Detail = detail
        };
        problem.Extensions["code"] = code;

        httpContext.Response.StatusCode = status;
        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        });
    }
}
