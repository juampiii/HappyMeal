namespace Happymeal.MenuPlanning.Domain;

/// <summary>
/// The copy that this service keeps of a recipe of the recipe book, built from its messages. The messages can arrive
/// in any order and more than once, so the highest <see cref="Version"/> applied decides what counts.
/// </summary>
public sealed class Recipe
{
    public const int NameMaxLength = 200;

    private Recipe()
    {
    }

    public Guid Id { get; private set; }

    public Guid HouseholdId { get; private set; }

    /// <summary>The last known name. It is empty only for a recipe that was hidden before it was ever seen.</summary>
    public string Name { get; private set; } = string.Empty;

    public int? Servings { get; private set; }

    public bool IsHidden { get; private set; }

    /// <summary>The highest version applied, of either message.</summary>
    public int Version { get; private set; }

    /// <summary>Concurrency token. Two messages of the same recipe can be handled at the same time.</summary>
    public uint Revision { get; private set; }

    public static Recipe CreatePublished(Guid id, Guid householdId, int version, string name, int? servings)
    {
        return new Recipe
        {
            Id = id,
            HouseholdId = householdId,
            Version = version,
            Name = name,
            Servings = servings
        };
    }

    /// <summary>A hidden recipe is remembered even if it was never seen, so a later, older publication cannot show it.</summary>
    public static Recipe CreateHidden(Guid id, Guid householdId, int version)
    {
        return new Recipe
        {
            Id = id,
            HouseholdId = householdId,
            Version = version,
            IsHidden = true
        };
    }

    /// <summary>
    /// Applies a publication. Only a version strictly lower than the stored one is ignored. A higher one makes the
    /// recipe available; the same one repeats what is already stored and never shows a recipe hidden at that version.
    /// </summary>
    /// <returns>False when the message was ignored.</returns>
    public bool ApplyPublished(int version, string name, int? servings)
    {
        if (version < Version)
        {
            return false;
        }

        if (version > Version)
        {
            IsHidden = false;
        }

        Version = version;
        Name = name;
        Servings = servings;

        return true;
    }

    /// <summary>Applies a hiding. Only a version strictly lower than the stored one is ignored. The name is kept.</summary>
    /// <returns>False when the message was ignored.</returns>
    public bool ApplyHidden(int version)
    {
        if (version < Version)
        {
            return false;
        }

        Version = version;
        IsHidden = true;

        return true;
    }
}
