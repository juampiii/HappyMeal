using Happymeal.API.Dtos;
using Happymeal.Application.Features.Recipes.Commands.CreateRecipe;
using Happymeal.Application.Features.Recipes.Commands.UpdateRecipe;
using Happymeal.Application.Features.Recipes.Queries.RecognizeIngredients;

namespace Happymeal.API.Mappers;

public static class RecipeMapper
{
    public static CreateRecipeFeature.Command MapToCommand(
        CreateRecipeRequestDto request)
    {
        return new CreateRecipeFeature.Command(
            Id: request.Id,
            Name: request.Name ?? string.Empty,
            Description: request.Description,
            Ingredients: request.Ingredients,
            Steps: request.Steps,
            Servings: request.Servings,
            PreparationMinutes: request.PreparationMinutes,
            Tags: request.Tags);
    }

    public static RecognizeIngredientsFeature.Query MapToQuery(
        RecognizeIngredientsRequestDto request)
    {
        return new RecognizeIngredientsFeature.Query(Text: request.Text);
    }

    public static UpdateRecipeFeature.Command MapToCommand(
        UpdateRecipeRequestDto request,
        Guid id)
    {
        return new UpdateRecipeFeature.Command(
            Id: id,
            Name: request.Name ?? string.Empty,
            Description: request.Description,
            Ingredients: request.Ingredients,
            Steps: request.Steps,
            Servings: request.Servings,
            PreparationMinutes: request.PreparationMinutes,
            Tags: request.Tags);
    }
}
