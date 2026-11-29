using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Hosting;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class GoogleAuthenticationOptionsValidatorTests
{
    private static GoogleAuthenticationOptionsValidator CreateValidator(string environmentName)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        return new GoogleAuthenticationOptionsValidator(environment);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenClientIdIsMissingOutsideTests_ShouldFail(string clientId)
    {
        var result = CreateValidator("Production")
            .Validate(null, new GoogleAuthenticationOptions { ClientId = clientId });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Authentication:Google:ClientId");
    }

    [Fact]
    public void Validate_WhenClientIdIsConfigured_ShouldSucceed()
    {
        var result = CreateValidator("Production")
            .Validate(null, new GoogleAuthenticationOptions { ClientId = "client.apps.googleusercontent.com" });

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WhenRunningTests_ShouldNotRequireAClientId()
    {
        var result = CreateValidator("Testing").Validate(null, new GoogleAuthenticationOptions());

        result.Succeeded.Should().BeTrue();
    }
}
