namespace Happymeal.MenuPlanning.Domain;

/// <summary>A recipe planned in a meal. It points at the recipe by id only: the name and whether it is hidden are read from the copy.</summary>
public sealed class PlannedRecipe
{
    private PlannedRecipe()
    {
    }

    internal PlannedRecipe(Guid id, Guid recipeId, int servings, int position)
    {
        Id = id;
        RecipeId = recipeId;
        Servings = servings;
        Position = position;
    }

    public Guid Id { get; private set; }

    public Guid MealId { get; private set; }

    public Guid RecipeId { get; private set; }

    public int Servings { get; internal set; }

    /// <summary>The order in which it was added to the meal: always after the ones that are still there.</summary>
    public int Position { get; private set; }

    internal void ReplaceRecipe(Guid recipeId)
    {
        RecipeId = recipeId;
    }
}
