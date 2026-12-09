using Happymeal.MenuPlanning.API.Dtos;
using Happymeal.MenuPlanning.API.Extensions;
using Happymeal.MenuPlanning.API.Mappers;
using Happymeal.MenuPlanning.Application.Features.Menus;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.AddPlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.ChangeServings;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.RemovePlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Commands.ReplacePlannedRecipe;
using Happymeal.MenuPlanning.Application.Features.Menus.Queries.GetWeek;
using Microsoft.AspNetCore.Mvc;

namespace Happymeal.MenuPlanning.API.Controllers;

/// <summary>
/// The menu of the household of the session. The literal route <c>api/menus/recipes</c> of
/// <see cref="RecipesController"/> wins over <c>{weekStart}</c>, so "recipes" is never read as a week.
/// </summary>
[ApiController]
[Route("api/menus")]
public sealed class MenusController : ControllerBase
{
    private const string MealRoute = "{weekStart}/days/{day}/meals/{mealType}/recipes";

    [HttpGet("{weekStart}")]
    [ProducesResponseType<WeekResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWeekAsync(
        string weekStart,
        [FromServices] GetWeekFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetWeekFeature.Query(weekStart), cancellationToken);

        return this.ToActionResult(result);
    }

    [HttpPost(MealRoute)]
    [ProducesResponseType<PlannedRecipeResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddAsync(
        string weekStart,
        string day,
        string mealType,
        [FromBody] AddPlannedRecipeRequest request,
        [FromServices] AddPlannedRecipeFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var command = new AddPlannedRecipeFeature.Command(
            WeekStart: weekStart,
            Day: day,
            MealType: mealType,
            RecipeId: request.RecipeId,
            Servings: ServingsMapper.Read(request.Servings));
        var result = await handler.HandleAsync(command, cancellationToken);

        return this.ToActionResult(result, planned => StatusCode(StatusCodes.Status201Created, planned));
    }

    [HttpPut(MealRoute + "/{plannedRecipeId:guid}")]
    [ProducesResponseType<PlannedRecipeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeServingsAsync(
        string weekStart,
        string day,
        string mealType,
        Guid plannedRecipeId,
        [FromBody] ChangeServingsRequest request,
        [FromServices] ChangeServingsFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var command = new ChangeServingsFeature.Command(
            WeekStart: weekStart,
            Day: day,
            MealType: mealType,
            PlannedRecipeId: plannedRecipeId,
            Servings: ServingsMapper.Read(request.Servings) ?? 0);
        var result = await handler.HandleAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }

    [HttpPut(MealRoute + "/{plannedRecipeId:guid}/recipe")]
    [ProducesResponseType<PlannedRecipeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReplaceRecipeAsync(
        string weekStart,
        string day,
        string mealType,
        Guid plannedRecipeId,
        [FromBody] ReplacePlannedRecipeRequest request,
        [FromServices] ReplacePlannedRecipeFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var command = new ReplacePlannedRecipeFeature.Command(
            WeekStart: weekStart,
            Day: day,
            MealType: mealType,
            PlannedRecipeId: plannedRecipeId,
            RecipeId: request.RecipeId);
        var result = await handler.HandleAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }

    [HttpDelete(MealRoute + "/{plannedRecipeId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveAsync(
        string weekStart,
        string day,
        string mealType,
        Guid plannedRecipeId,
        [FromServices] RemovePlannedRecipeFeature.Handler handler,
        CancellationToken cancellationToken)
    {
        var command = new RemovePlannedRecipeFeature.Command(
            WeekStart: weekStart,
            Day: day,
            MealType: mealType,
            PlannedRecipeId: plannedRecipeId);
        var result = await handler.HandleAsync(command, cancellationToken);

        return this.ToActionResult(result);
    }
}
