using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.Application.Features.Auth;

internal static class AuthValidation
{
    public static Error Required(string propertyName)
    {
        return Error.Validation([new ValidationFailure(
            propertyName,
            $"{propertyName} is required.",
            ValidationErrorCodes.Required)]);
    }
}
