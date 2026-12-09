using Microsoft.Extensions.Options;

namespace Happymeal.MenuPlanning.Infrastructure.Authentication;

/// <summary>Stops the application at startup, with a clear message, when the address of the API is unusable.</summary>
internal sealed class SessionValidationOptionsValidator : IValidateOptions<SessionValidationOptions>
{
    public ValidateOptionsResult Validate(string? name, SessionValidationOptions options)
    {
        var setting = $"{SessionValidationOptions.SectionName}:{nameof(SessionValidationOptions.ApiAddress)}";
        if (!Uri.TryCreate(options.ApiAddress, UriKind.Absolute, out var address)
            || address.Scheme is not ("http" or "https"))
        {
            return ValidateOptionsResult.Fail($"'{setting}' must be the absolute http or https address of the API.");
        }

        return ValidateOptionsResult.Success;
    }
}
