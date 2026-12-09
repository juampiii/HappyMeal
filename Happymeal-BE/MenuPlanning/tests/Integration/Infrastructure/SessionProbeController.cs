using Happymeal.MenuPlanning.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

public sealed record ProbedSession(Guid HouseholdId, int HouseholdSize);

/// <summary>
/// A route that needs a session, only for these tests: the service has no business route yet. It has no attribute of
/// its own, so it is protected by the same default as every route of the service.
/// </summary>
[ApiController]
[Route("test/session")]
public sealed class SessionProbeController(ICurrentHousehold household) : ControllerBase
{
    [HttpGet]
    public ProbedSession Get()
    {
        return new ProbedSession(household.Id, household.Size);
    }
}
