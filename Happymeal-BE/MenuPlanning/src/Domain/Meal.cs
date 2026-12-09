namespace Happymeal.MenuPlanning.Domain;

/// <summary>The lunch or the dinner of a day of a week. It exists once something was planned in it.</summary>
public sealed class Meal
{
    private readonly List<PlannedRecipe> _plannedRecipes = [];

    private Meal()
    {
    }

    internal Meal(Guid id, DayOfWeek day, MealType mealType)
    {
        Id = id;
        Day = day;
        MealType = mealType;
    }

    public Guid Id { get; private set; }

    public Guid WeeklyMenuId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public MealType MealType { get; private set; }

    /// <summary>The planned recipes. Their order is given by <see cref="PlannedRecipe.Position"/>.</summary>
    public IReadOnlyCollection<PlannedRecipe> PlannedRecipes => _plannedRecipes;

    internal bool Contains(Guid recipeId)
    {
        return _plannedRecipes.Any(planned => planned.RecipeId == recipeId);
    }

    internal PlannedRecipe? Find(Guid plannedRecipeId)
    {
        return _plannedRecipes.FirstOrDefault(planned => planned.Id == plannedRecipeId);
    }

    internal PlannedRecipe Add(Guid recipeId, int servings)
    {
        var position = _plannedRecipes.Count == 0 ? 1 : _plannedRecipes.Max(planned => planned.Position) + 1;
        var planned = new PlannedRecipe(Guid.CreateVersion7(), recipeId, servings, position);
        _plannedRecipes.Add(planned);

        return planned;
    }

    internal void Remove(PlannedRecipe planned)
    {
        _plannedRecipes.Remove(planned);
    }
}
