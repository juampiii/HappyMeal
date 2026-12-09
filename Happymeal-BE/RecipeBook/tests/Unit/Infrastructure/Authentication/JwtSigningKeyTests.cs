using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class JwtSigningKeyTests
{
    private static JwtSigningKey CreateSigningKey(string privateKey)
    {
        return new JwtSigningKey(Options.Create(new JwtOptions { PrivateKey = privateKey }));
    }

    [Fact]
    public void KeyId_ShouldBeTheRfc7638ThumbprintOfThePublicKey()
    {
        // Arrange
        using var sut = CreateSigningKey(TestKeys.CreatePrivateKey());
        var publicJwk = new JsonWebKey { Kty = "EC", Crv = "P-256", X = sut.X, Y = sut.Y };

        // Act
        var thumbprint = Base64UrlEncoder.Encode(publicJwk.ComputeJwkThumbprint());

        // Assert
        sut.KeyId.Should().Be(thumbprint);
        sut.PublicKey.KeyId.Should().Be(thumbprint);
        sut.PrivateKey.KeyId.Should().Be(thumbprint);
    }

    [Fact]
    public void PublicKey_ShouldHoldNoPrivateKeyMaterial()
    {
        // Arrange
        using var sut = CreateSigningKey(TestKeys.CreatePrivateKey());

        // Act
        var export = () => sut.PublicKey.ECDsa.ExportParameters(includePrivateParameters: true);

        // Assert
        export.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void Constructor_WhenPrivateKeyIsMissing_ShouldFailClearly()
    {
        // Act
        var create = () => CreateSigningKey(string.Empty);

        // Assert
        create.Should().Throw<InvalidOperationException>().WithMessage("*Authentication:Jwt:PrivateKey*not configured*");
    }
}
