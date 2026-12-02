using Happymeal.Common.Results;
using Happymeal.Common.Validation;
using Happymeal.Domain.Base;
using Happymeal.Domain.Params;

namespace Happymeal.Domain;

/// <summary>A person authorized to use the recipe book of a household, identified by their Google email.</summary>
public sealed class HouseholdMember : Entity, IAuditable
{
    public const int EmailMaxLength = 254;

    public Guid HouseholdId { get; private set; }

    /// <summary>The email in its normalized form (trimmed, lower case), so uniqueness ignores case.</summary>
    public string Email { get; private set; } = null!;

    public DateTimeOffset CreatedOn { get; private set; }
    public string CreatedBy { get; private set; } = null!;
    public DateTimeOffset? ModifiedOn { get; private set; }
    public string? ModifiedBy { get; private set; }

    public static Result<HouseholdMember> Create(Guid id, Guid householdId, HouseholdMemberParams parameters)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(householdId, Guid.Empty);

        if (ValidateId(id).Concat(parameters.Validate()).ToValidationError() is { } error)
        {
            return error;
        }

        return Result.Success(new HouseholdMember(id)
        {
            HouseholdId = householdId,
            Email = NormalizeEmail(parameters.Email)
        });
    }

    /// <summary>Trims and lower-cases an email so any casing compares equal.</summary>
    public static string NormalizeEmail(string email)
    {
        return email.Trim().ToLowerInvariant();
    }

    private static IEnumerable<ValidationFailure> ValidateId(Guid id)
    {
        if (id == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(Id), "Id must not be empty.", ValidationErrorCodes.EmptyId);
        }
    }

    private HouseholdMember(Guid id) : base(id)
    {
    }
}
