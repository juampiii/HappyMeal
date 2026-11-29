using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Text;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>Stops the application at startup, with a clear message, when the token settings are unusable.</summary>
internal sealed class JwtOptionsValidator(IHostEnvironment environment) : IValidateOptions<JwtOptions>
{
    /// <summary>The environment name integration tests run in. Tests may start without token settings.</summary>
    public const string TestingEnvironmentName = "Testing";

    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (environment.IsEnvironment(TestingEnvironmentName))
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        var keyName = $"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}";
        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add($"'{keyName}' is not configured. Set it to a random secret of at least {JwtOptions.MinimumSigningKeyBytes} bytes.");
        }
        else if (Encoding.UTF8.GetByteCount(options.SigningKey) < JwtOptions.MinimumSigningKeyBytes)
        {
            failures.Add($"'{keyName}' must be at least {JwtOptions.MinimumSigningKeyBytes} bytes long.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add($"'{JwtOptions.SectionName}:{nameof(JwtOptions.Issuer)}' must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add($"'{JwtOptions.SectionName}:{nameof(JwtOptions.Audience)}' must not be empty.");
        }

        if (options.AccessTokenMinutes <= 0)
        {
            failures.Add($"'{JwtOptions.SectionName}:{nameof(JwtOptions.AccessTokenMinutes)}' must be greater than zero.");
        }

        if (options.RefreshTokenDays <= 0)
        {
            failures.Add($"'{JwtOptions.SectionName}:{nameof(JwtOptions.RefreshTokenDays)}' must be greater than zero.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
