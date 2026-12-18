using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>
/// A route that writes a log line while a request is handled, only for these tests: the service logs nothing on its
/// business routes. Like every route of the service, it needs a session.
/// </summary>
[ApiController]
[Route("test/telemetry")]
public sealed class TelemetryProbeController(ILogger<TelemetryProbeController> logger) : ControllerBase
{
    public const string LoggedMessage = "The telemetry probe was handled";

    [HttpGet]
    public IActionResult Get()
    {
        logger.LogInformation(LoggedMessage);
        return Ok();
    }
}
