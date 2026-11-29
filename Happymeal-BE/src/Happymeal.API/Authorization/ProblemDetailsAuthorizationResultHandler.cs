using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Happymeal.API.Authorization;

/// <summary>
/// Answers a forbidden request with the <c>auth.notMember</c> ProblemDetails. Challenges go to the JWT bearer
/// scheme, whose challenge event writes <c>auth.unauthenticated</c>.
/// </summary>
public sealed class ProblemDetailsAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden)
        {
            return AuthProblemDetails.WriteNotMemberAsync(context);
        }

        return _default.HandleAsync(next, context, policy, authorizeResult);
    }
}
