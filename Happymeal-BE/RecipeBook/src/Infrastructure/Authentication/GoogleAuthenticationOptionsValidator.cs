using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>Stops the application at startup, with a clear message, when the Google client id is missing.</summary>
internal sealed class GoogleAuthenticationOptionsValidator(IHostEnvironment environment)
    : IValidateOptions<GoogleAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, GoogleAuthenticationOptions options)
    {
        if (environment.IsEnvironment(JwtOptionsValidator.TestingEnvironmentName))
        {
            return ValidateOptionsResult.Success;
        }

        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            return ValidateOptionsResult.Fail(
                $"'{GoogleAuthenticationOptions.SectionName}:{nameof(GoogleAuthenticationOptions.ClientId)}' is not configured. Set it to the Google OAuth client id of the web application.");
        }

        return ValidateOptionsResult.Success;
    }
}
