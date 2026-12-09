using System.Security.Claims;
using Happymeal.MenuPlanning.API.Authorization;

namespace Happymeal.MenuPlanning.UnitTests.API;

public class HouseholdClaimsTests
{
    private static readonly Guid HouseholdId = Guid.CreateVersion7();

    private static ClaimsPrincipal PrincipalWith(params (string Type, string Value)[] claims)
    {
        return new ClaimsPrincipal(new ClaimsIdentity(
            claims.Select(claim => new Claim(claim.Type, claim.Value)),
            "test"));
    }

    [Fact]
    public void TryRead_ReturnsTheHouseholdAndItsSize()
    {
        var user = PrincipalWith(
            (HouseholdClaims.HouseholdId, HouseholdId.ToString()),
            (HouseholdClaims.HouseholdSize, "2"));

        HouseholdClaims.TryRead(user, out var id, out var size).Should().BeTrue();

        id.Should().Be(HouseholdId);
        size.Should().Be(2);
    }

    [Fact]
    public void TryRead_Fails_WhenTheSizeIsMissing()
    {
        var user = PrincipalWith((HouseholdClaims.HouseholdId, HouseholdId.ToString()));

        HouseholdClaims.TryRead(user, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void TryRead_Fails_WhenTheHouseholdIsMissing()
    {
        var user = PrincipalWith((HouseholdClaims.HouseholdSize, "2"));

        HouseholdClaims.TryRead(user, out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("two")]
    [InlineData("1.5")]
    [InlineData("")]
    public void TryRead_Fails_WhenTheSizeIsNotAPositiveInteger(string size)
    {
        var user = PrincipalWith(
            (HouseholdClaims.HouseholdId, HouseholdId.ToString()),
            (HouseholdClaims.HouseholdSize, size));

        HouseholdClaims.TryRead(user, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void TryRead_Fails_WhenTheHouseholdIsEmpty()
    {
        var user = PrincipalWith(
            (HouseholdClaims.HouseholdId, Guid.Empty.ToString()),
            (HouseholdClaims.HouseholdSize, "2"));

        HouseholdClaims.TryRead(user, out _, out _).Should().BeFalse();
    }
}
