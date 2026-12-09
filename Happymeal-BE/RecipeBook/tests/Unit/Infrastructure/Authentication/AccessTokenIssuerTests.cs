using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class AccessTokenIssuerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Issue_ShouldSignAValidEs256TokenWithKeyIdMemberHouseholdAndExpiry()
    {
        // Arrange
        var memberId = Guid.CreateVersion7();
        var householdId = Guid.CreateVersion7();
        var options = Options.Create(new JwtOptions
        {
            PrivateKey = TestKeys.CreatePrivateKey(),
            Issuer = "happymeal-test",
            Audience = "happymeal-test-clients",
            AccessTokenMinutes = 15
        });
        using var signingKey = new JwtSigningKey(options);
        var sut = new AccessTokenIssuer(options, new FixedTimeProvider(Now), signingKey);

        // Act
        var token = sut.Issue(memberId, "ana@example.com", householdId, 3);

        // Assert
        token.ExpiresAt.Should().Be(Now.AddMinutes(15));
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, new TokenValidationParameters
        {
            ValidIssuer = "happymeal-test",
            ValidAudience = "happymeal-test-clients",
            IssuerSigningKey = signingKey.PublicKey,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidateLifetime = false
        });
        validation.IsValid.Should().BeTrue();
        var jwt = (JsonWebToken)validation.SecurityToken;
        jwt.Alg.Should().Be("ES256");
        jwt.Kid.Should().Be(signingKey.KeyId);
        jwt.GetClaim("sub").Value.Should().Be(memberId.ToString());
        jwt.GetClaim("email").Value.Should().Be("ana@example.com");
        jwt.GetClaim("household_id").Value.Should().Be(householdId.ToString());
        jwt.GetClaim("household_size").ValueType.Should().Be(ClaimValueTypes.Integer32);
        jwt.GetPayloadValue<int>("household_size").Should().Be(3);
        jwt.IssuedAt.Should().Be(Now.UtcDateTime);
        jwt.ValidFrom.Should().Be(Now.UtcDateTime);
        jwt.ValidTo.Should().Be(Now.AddMinutes(15).UtcDateTime);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
