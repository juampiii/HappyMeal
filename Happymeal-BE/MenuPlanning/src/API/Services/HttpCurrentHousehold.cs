using Happymeal.MenuPlanning.API.Authorization;
using Happymeal.MenuPlanning.Application.Common.Interfaces;

namespace Happymeal.MenuPlanning.API.Services;

/// <summary>Reads the household from the token of the request, which the authentication has already checked.</summary>
internal sealed class HttpCurrentHousehold(IHttpContextAccessor httpContextAccessor) : ICurrentHousehold
{
    private readonly Lazy<(Guid Id, int Size)> _household = new(() =>
    {
        var user = httpContextAccessor.HttpContext?.User
            ?? throw new InvalidOperationException("There is no request.");
        return HouseholdClaims.TryRead(user, out var id, out var size)
            ? (id, size)
            : throw new InvalidOperationException("The session does not state its household.");
    });

    public Guid Id => _household.Value.Id;

    public int Size => _household.Value.Size;
}
