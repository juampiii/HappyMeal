using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace Happymeal.IntegrationTests.Auth;

public class SigningKeyStartupTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    [Theory]
    [InlineData("")]
    [InlineData("not-a-private-key!")]
    public void Start_WhenPrivateKeyIsUnusableOutsideTests_ShouldFailNamingTheSetting(string privateKey)
    {
        // Arrange
        using var productionFactory = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Authentication:Google:ClientId", "test-client-id");
            builder.UseSetting("Authentication:Jwt:PrivateKey", privateKey);
        });

        // Act
        var start = () => productionFactory.CreateClient();

        // Assert
        start.Should().Throw<OptionsValidationException>().WithMessage("*Authentication:Jwt:PrivateKey*");
    }
}
