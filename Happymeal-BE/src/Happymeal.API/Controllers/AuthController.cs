using Happymeal.API.Dtos;
using Happymeal.API.Extensions;
using Happymeal.API.Mappers;
using Happymeal.Application.Common.Messaging;
using Happymeal.Application.Features.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Happymeal.API.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    /// <summary>Signs a household member in with a Google ID token.</summary>
    [HttpPost("google")]
    [ProducesResponseType<SessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExchangeGoogleTokenAsync(
        [FromBody] GoogleSignInRequestDto request,
        CancellationToken cancellationToken)
    {
        var command = AuthMapper.MapToCommand(request);
        var result = await sender.SendAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }

    /// <summary>Exchanges a refresh token for a new session. The used refresh token stops working.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType<SessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RefreshAsync(
        [FromBody] RefreshSessionRequestDto request,
        CancellationToken cancellationToken)
    {
        var command = AuthMapper.MapToCommand(request);
        var result = await sender.SendAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }

    /// <summary>Revokes a refresh token. An unknown token is ignored.</summary>
    [HttpPost("sign-out")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SignOutAsync(
        [FromBody] SignOutRequestDto request,
        CancellationToken cancellationToken)
    {
        var command = AuthMapper.MapToCommand(request);
        var result = await sender.SendAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }
}
