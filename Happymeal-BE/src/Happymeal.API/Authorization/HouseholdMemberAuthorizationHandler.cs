using Happymeal.Application.Common.Messaging;
using Happymeal.Application.Features.Household.Queries.IsHouseholdMember;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace Happymeal.API.Authorization;

/// <summary>Checks the membership on every request, so a removed member loses access with a still valid token.</summary>
public sealed class HouseholdMemberAuthorizationHandler(ISender sender)
    : AuthorizationHandler<HouseholdMemberRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        HouseholdMemberRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var email = context.User.FindFirstValue("email") ?? context.User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        var cancellationToken = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        var isMember = await sender.SendAsync(new IsHouseholdMemberFeature.Query(email), cancellationToken);
        if (isMember.IsFailure)
        {
            throw new InvalidOperationException("The household membership could not be checked.");
        }

        if (isMember.Value)
        {
            context.Succeed(requirement);
        }
    }
}
