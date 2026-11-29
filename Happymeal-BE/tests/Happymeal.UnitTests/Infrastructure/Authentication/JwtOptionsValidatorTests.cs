using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Hosting;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class JwtOptionsValidatorTests
{
    private static JwtOptionsValidator CreateValidator(string environmentName)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        return new JwtOptionsValidator(environment);
    }

    [Fact]
    public void Validate_WhenSigningKeyIsMissingOutsideTests_ShouldFail()
    {
        var result = CreateValidator("Production").Validate(null, new JwtOptions());

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Authentication:Jwt:SigningKey");
    }

    [Fact]
    public void Validate_WhenSigningKeyIsShortOutsideTests_ShouldFail()
    {
        var result = CreateValidator("Development").Validate(null, new JwtOptions { SigningKey = "short" });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("at least 32 bytes");
    }

    [Fact]
    public void Validate_WhenSettingsAreValid_ShouldSucceed()
    {
        var result = CreateValidator("Production")
            .Validate(null, new JwtOptions { SigningKey = new string('k', 32) });

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WhenRunningTests_ShouldNotRequireASigningKey()
    {
        var result = CreateValidator("Testing").Validate(null, new JwtOptions());

        result.Succeeded.Should().BeTrue();
    }
}
