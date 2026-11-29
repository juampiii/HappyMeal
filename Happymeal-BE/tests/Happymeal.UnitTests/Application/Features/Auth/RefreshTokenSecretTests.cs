using Happymeal.Application.Features.Auth;

namespace Happymeal.UnitTests.Application.Features.Auth;

public class RefreshTokenSecretTests
{
    [Fact]
    public void Generate_ShouldReturnDistinctBase64UrlTokensOf256Bits()
    {
        // Act
        var first = RefreshTokenSecret.Generate();
        var second = RefreshTokenSecret.Generate();

        // Assert
        first.Should().NotBe(second);
        first.Should().HaveLength(43).And.MatchRegex("^[A-Za-z0-9_-]+$");
    }

    [Fact]
    public void Hash_ShouldBeDeterministicAndDifferentFromTheRawToken()
    {
        // Arrange
        var raw = RefreshTokenSecret.Generate();

        // Act
        var first = RefreshTokenSecret.Hash(raw);
        var second = RefreshTokenSecret.Hash(raw);

        // Assert
        first.Should().Be(second);
        first.Should().NotBe(raw);
        first.Should().HaveLength(43).And.MatchRegex("^[A-Za-z0-9_-]+$");
    }
}
