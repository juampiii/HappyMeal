using Happymeal.Common.Validation;

namespace Happymeal.Domain.Params;

public sealed record HouseholdMemberParams(string Email) : IValidatable
{
    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(Email))
        {
            yield return new ValidationFailure(nameof(Email), "Email is required.", ValidationErrorCodes.Required);
            yield break;
        }

        var email = Email.Trim();
        if (email.Length > HouseholdMember.EmailMaxLength)
        {
            yield return new ValidationFailure(nameof(Email), $"Email must be {HouseholdMember.EmailMaxLength} characters or fewer.",
                ValidationErrorCodes.MaxLength, new Dictionary<string, object> { ["max"] = HouseholdMember.EmailMaxLength });
        }

        var separatorIndex = email.IndexOf('@');
        var hasSingleSeparator = separatorIndex > 0
            && separatorIndex < email.Length - 1
            && separatorIndex == email.LastIndexOf('@');
        if (!hasSingleSeparator || email.Any(char.IsWhiteSpace))
        {
            yield return new ValidationFailure(nameof(Email), "Email is not valid.", ValidationErrorCodes.Invalid);
        }
    }
}
