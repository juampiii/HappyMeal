using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class AccessTokenIssuerTests
{
    private const string SigningKey = "unit-test-signing-key-with-at-least-32-bytes";
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    private static AccessTokenIssuer CreateIssuer(string signingKey = SigningKey, int minutes = 15)
    {
        var options = new JwtOptions
        {
            SigningKey = signingKey,
            Issuer = "happymeal-test",
            Audience = "happymeal-test-clients",
            AccessTokenMinutes = minutes
        };
        return new AccessTokenIssuer(Options.Create(options), new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task Issue_ShouldSignAValidTokenWithSubEmailAndExpiry()
    {
        // Arrange
        var memberId = Guid.CreateVersion7();
        var sut = CreateIssuer();

        // Act
        var token = sut.Issue(memberId, "ana@example.com");

        // Assert
        token.ExpiresAt.Should().Be(Now.AddMinutes(15));
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, new TokenValidationParameters
        {
            ValidIssuer = "happymeal-test",
            ValidAudience = "happymeal-test-clients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = false
        });
        validation.IsValid.Should().BeTrue();
        var jwt = (JsonWebToken)validation.SecurityToken;
        jwt.GetClaim("sub").Value.Should().Be(memberId.ToString());
        jwt.GetClaim("email").Value.Should().Be("ana@example.com");
        jwt.ValidTo.Should().Be(Now.AddMinutes(15).UtcDateTime);
    }

    [Fact]
    public void Constructor_WhenSigningKeyIsTooShort_ShouldFailClearly()
    {
        // Act
        var create = () => CreateIssuer("too-short");

        // Assert
        create.Should().Throw<InvalidOperationException>().WithMessage("*Authentication:Jwt:SigningKey*32 bytes*");
    }

    [Fact]
    public void Constructor_WhenSigningKeyIsMissing_ShouldFailClearly()
    {
        // Act
        var create = () => CreateIssuer(string.Empty);

        // Assert
        create.Should().Throw<InvalidOperationException>().WithMessage("*Authentication:Jwt:SigningKey*");
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
