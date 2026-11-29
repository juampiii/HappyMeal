namespace Happymeal.Infrastructure.Household;

/// <summary>Household settings read from the <c>Household</c> configuration section.</summary>
public sealed class HouseholdOptions
{
    public const string SectionName = "Household";

    /// <summary>Emails of the members to create on startup when they do not exist yet.</summary>
    public string[] Members { get; set; } = [];
}
