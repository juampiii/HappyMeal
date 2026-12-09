using System.Globalization;
using System.Security.Claims;

namespace Happymeal.MenuPlanning.API.Authorization;

/// <summary>Reads the household of a session from its token.</summary>
internal static class HouseholdClaims
{
    public const string HouseholdId = "household_id";
    public const string HouseholdSize = "household_size";

    /// <summary>
    /// True when the token names a household and the number of its members. A token issued before the size was added
    /// has no such claim, so it does not identify a session for this service.
    /// </summary>
    public static bool TryRead(ClaimsPrincipal user, out Guid householdId, out int householdSize)
    {
        householdSize = 0;
        if (!Guid.TryParse(user.FindFirstValue(HouseholdId), out householdId) || householdId == Guid.Empty)
        {
            return false;
        }

        return int.TryParse(
                user.FindFirstValue(HouseholdSize),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out householdSize)
            && householdSize >= 1;
    }
}
