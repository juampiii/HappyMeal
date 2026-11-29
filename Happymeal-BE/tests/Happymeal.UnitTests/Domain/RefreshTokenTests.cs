using Happymeal.Domain;

namespace Happymeal.UnitTests.Domain;

public class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);

    private static RefreshToken CreateToken(DateTimeOffset? expiresOn = null)
    {
        return RefreshToken.Issue(Guid.CreateVersion7(), Guid.CreateVersion7(), "hash", "Ana", expiresOn ?? Now.AddDays(90));
    }

    [Fact]
    public void IsActive_WhenNewAndNotExpired_ShouldBeTrue()
    {
        CreateToken().IsActive(Now).Should().BeTrue();
    }

    [Fact]
    public void IsActive_WhenExpired_ShouldBeFalse()
    {
        CreateToken(Now.AddDays(1)).IsActive(Now.AddDays(1)).Should().BeFalse();
    }

    [Fact]
    public void IsActive_WhenUsed_ShouldBeFalse()
    {
        var token = CreateToken();
        token.MarkUsed(Now);
        token.IsActive(Now).Should().BeFalse();
    }

    [Fact]
    public void IsActive_WhenRevoked_ShouldBeFalse()
    {
        var token = CreateToken();
        token.Revoke(Now);
        token.IsActive(Now).Should().BeFalse();
    }

    [Fact]
    public void Revoke_WhenCalledTwice_ShouldKeepFirstTime()
    {
        var token = CreateToken();
        token.Revoke(Now);
        token.Revoke(Now.AddHours(1));
        token.RevokedOn.Should().Be(Now);
    }

    [Fact]
    public void Issue_WhenDisplayNameIsBlank_ShouldStoreNull()
    {
        var token = RefreshToken.Issue(Guid.CreateVersion7(), Guid.CreateVersion7(), "hash", "  ", Now.AddDays(1));
        token.DisplayName.Should().BeNull();
    }

    [Fact]
    public void Issue_WhenDisplayNameIsTooLong_ShouldTruncateIt()
    {
        var token = RefreshToken.Issue(Guid.CreateVersion7(), Guid.CreateVersion7(), "hash", new string('a', 400), Now.AddDays(1));
        token.DisplayName.Should().HaveLength(RefreshToken.DisplayNameMaxLength);
    }
}
