using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Hosting;
using System.Security.Cryptography;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class JwtOptionsValidatorTests
{
    private const string SettingName = "Authentication:Jwt:PrivateKey";

    private static JwtOptionsValidator CreateValidator(string environmentName)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        return new JwtOptionsValidator(environment);
    }

    private static string CreateUnusableKey(string kind)
    {
        using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var rsa = RSA.Create(2048);
        return kind switch
        {
            "not base64" => "this-is-not-base64!",
            "not a key" => Convert.ToBase64String(new byte[64]),
            "SEC1" => Convert.ToBase64String(p256.ExportECPrivateKey()),
            "public key only" => Convert.ToBase64String(p256.ExportSubjectPublicKeyInfo()),
            "another curve" => Convert.ToBase64String(p384.ExportPkcs8PrivateKey()),
            "RSA" => Convert.ToBase64String(rsa.ExportPkcs8PrivateKey()),
            "trailing bytes" => Convert.ToBase64String([.. p256.ExportPkcs8PrivateKey(), 0]),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WhenPrivateKeyIsMissingOutsideTests_ShouldFailNamingTheSetting(string privateKey)
    {
        var result = CreateValidator("Production").Validate(null, new JwtOptions { PrivateKey = privateKey });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(SettingName);
    }

    [Theory]
    [InlineData("not base64")]
    [InlineData("not a key")]
    [InlineData("SEC1")]
    [InlineData("public key only")]
    [InlineData("another curve")]
    [InlineData("RSA")]
    [InlineData("trailing bytes")]
    public void Validate_WhenPrivateKeyIsInvalidOutsideTests_ShouldFailWithoutPrintingTheValue(string kind)
    {
        // Arrange
        var privateKey = CreateUnusableKey(kind);

        // Act
        var result = CreateValidator("Development").Validate(null, new JwtOptions { PrivateKey = privateKey });

        // Assert
        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(SettingName).And.NotContain(privateKey);
    }

    [Fact]
    public void Validate_WhenSettingsAreValid_ShouldSucceed()
    {
        var result = CreateValidator("Production")
            .Validate(null, new JwtOptions { PrivateKey = TestKeys.CreatePrivateKey() });

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public void Validate_WhenRunningTests_ShouldNotRequireAPrivateKey()
    {
        var result = CreateValidator("Testing").Validate(null, new JwtOptions());

        result.Succeeded.Should().BeTrue();
    }
}
