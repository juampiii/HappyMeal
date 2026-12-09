using Happymeal.MenuPlanning.Application.Features.Recipes.Queries.GetAvailableRecipes;
using Microsoft.AspNetCore.Mvc;

namespace Happymeal.MenuPlanning.API.Controllers;

[ApiController]
[Route("api/menus/recipes")]
public sealed class RecipesController : ControllerBase
{
    /// <summary>The published, not hidden recipes of the household of the session, by name.</summary>
    [HttpGet]
    [ProducesResponseType<GetAvailableRecipesFeature.Response>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAvailableAsync(
        [FromQuery] string? name,
        [FromServices] GetAvailableRecipesFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetAvailableRecipesFeature.Query(name), cancellationToken);

        // The query has no error to report: the household comes from a session that is already valid.
        return Ok(result.Value);
    }
}
