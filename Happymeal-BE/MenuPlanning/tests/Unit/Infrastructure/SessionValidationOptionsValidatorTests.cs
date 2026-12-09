using Happymeal.MenuPlanning.Infrastructure.Authentication;

namespace Happymeal.MenuPlanning.UnitTests.Infrastructure;

public class SessionValidationOptionsValidatorTests
{
    private readonly SessionValidationOptionsValidator _validator = new();

    [Theory]
    [InlineData("http://api:8080")]
    [InlineData("https://happymeal.example.com")]
    public void Validate_Succeeds_ForAnAbsoluteHttpAddress(string address)
    {
        var result = _validator.Validate(null, new SessionValidationOptions { ApiAddress = address });

        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("api:8080")]
    [InlineData("/relative")]
    [InlineData("ftp://api")]
    public void Validate_Fails_NamingTheSetting(string? address)
    {
        var result = _validator.Validate(null, new SessionValidationOptions { ApiAddress = address });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Authentication:ApiAddress");
    }
}
