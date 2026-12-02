using Happymeal.Domain;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Common.Messaging;
using Happymeal.Application.Features.Recipes.Mappers;
using Happymeal.Common.Results;
using Happymeal.Domain.Params;

namespace Happymeal.Application.Features.Recipes.Commands.UpdateRecipe;

public static class UpdateRecipeFeature
{
    public sealed record Command(
        Guid Id,
        string Name,
        string? Description = null,
        IReadOnlyList<IngredientParams>? Ingredients = null,
        IReadOnlyList<string>? Steps = null,
        int? Servings = null,
        int? PreparationMinutes = null,
        IReadOnlyList<string>? Tags = null) : ICommand<RecipeDto>;

    public sealed class Handler(IUnitOfWork unitOfWork, ICurrentHousehold currentHousehold) : ICommandHandler<Command, RecipeDto>
    {
        public async Task<Result<RecipeDto>> HandleAsync(
            Command command,
            CancellationToken cancellationToken = default)
        {
            var householdId = await currentHousehold.GetIdAsync(cancellationToken);
            var recipe = await unitOfWork.RecipeRepository.GetAsync(householdId, command.Id, cancellationToken);
            if (recipe is null)
            {
                return Error.NotFound($"Recipe {command.Id} was not found.", RecipeErrorCodes.NotFound);
            }

            if (await unitOfWork.RecipeRepository.NameExistsAsync(
                    householdId, command.Name?.Trim() ?? string.Empty, command.Id, cancellationToken))
            {
                return Error.Conflict("Recipe name already exists.", RecipeErrorCodes.NameAlreadyExists);
            }

            var parameters = RecipeMapper.MapToParams(command);
            var updateResult = recipe.Update(parameters);
            if (updateResult.IsFailure)
            {
                return updateResult.Error!;
            }

            var saved = await unitOfWork.TrySaveEntitiesAsync(cancellationToken);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }
            if (!saved.Value)
            {
                return Error.Failure("Recipe could not be persisted.", RecipePersistenceErrorCodes.SaveFailed);
            }
            return Result.Success(RecipeDto.From(recipe));
        }
    }
}
