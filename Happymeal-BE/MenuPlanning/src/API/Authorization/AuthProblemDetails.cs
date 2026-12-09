using Microsoft.AspNetCore.Mvc;

namespace Happymeal.MenuPlanning.API.Authorization;

/// <summary>Writes the answer to a request without a valid session, as the recipe book does.</summary>
internal static class AuthProblemDetails
{
    public const string UnauthenticatedCode = "auth.unauthenticated";

    public static async Task WriteUnauthenticatedAsync(HttpContext httpContext)
    {
        httpContext.Response.Headers.WWWAuthenticate = "Bearer";
        httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Detail = "A valid access token is required."
        };
        problem.Extensions["code"] = UnauthenticatedCode;

        var problemDetailsService = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        });
    }
}
