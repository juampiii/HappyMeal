using Microsoft.AspNetCore.Authorization;

namespace Happymeal.API.Authorization;

/// <summary>Requires that the email of the token belongs to an existing household member at request time.</summary>
public sealed class HouseholdMemberRequirement : IAuthorizationRequirement
{
    public const string PolicyName = "HouseholdMember";
}
