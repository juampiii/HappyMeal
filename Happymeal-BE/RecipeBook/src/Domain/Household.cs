using Happymeal.Domain.Base;

namespace Happymeal.Domain;

/// <summary>The group of members that shares a recipe book.</summary>
public sealed class Household : Entity, IAuditable
{
    public const int NameMaxLength = 100;

    /// <summary>The id of the only household, which the migration that introduced households inserts.</summary>
    public static readonly Guid DefaultId = new("019b2f4e-7c1a-7d3b-9e52-4a8f6c0d1b27");

    public string Name { get; private set; } = null!;

    public DateTimeOffset CreatedOn { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public DateTimeOffset? ModifiedOn { get; private set; }
    public string? ModifiedBy { get; private set; }

    public static Household Create(Guid id, string name)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(id, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, NameMaxLength);

        return new Household(id)
        {
            Name = name
        };
    }

    private Household(Guid id) : base(id)
    {
    }
}
