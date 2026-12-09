using Happymeal.Common.Results;
using Happymeal.MenuPlanning.Application.Common.Interfaces;

namespace Happymeal.MenuPlanning.Application.Features.Recipes.Queries.GetAvailableRecipes;

public static class GetAvailableRecipesFeature
{
    /// <summary>The most recipes an answer holds.</summary>
    public const int MaxItems = 100;

    /// <param name="Name">Optional text that the name contains, ignoring case.</param>
    public sealed record Query(string? Name);

    public sealed record Item(Guid Id, string Name, int? Servings);

    public sealed record Response(IReadOnlyList<Item> Items);

    public sealed class Handler(IRecipeRepository recipes, ICurrentHousehold household)
    {
        public async Task<Result<Response>> HandleAsync(Query query, CancellationToken cancellationToken = default)
        {
            var name = string.IsNullOrWhiteSpace(query.Name) ? null : query.Name.Trim();
            var found = await recipes.GetAvailableAsync(household.Id, name, MaxItems, cancellationToken);

            IReadOnlyList<Item> items = [.. found.Select(recipe => new Item(recipe.Id, recipe.Name, recipe.Servings))];

            return Result.Success(new Response(items));
        }
    }
}
