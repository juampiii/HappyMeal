using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Household.Queries.IsHouseholdMember;

namespace Happymeal.UnitTests.Application.Features.Household.Queries.IsHouseholdMember;

public class IsHouseholdMemberQueryHandlerTests
{
    private readonly IHouseholdMemberRepository _memberRepository;
    private readonly IsHouseholdMemberFeature.Handler _sut;

    public IsHouseholdMemberQueryHandlerTests()
    {
        _memberRepository = Substitute.For<IHouseholdMemberRepository>();
        _sut = new IsHouseholdMemberFeature.Handler(_memberRepository);
    }

    [Theory]
    [InlineData("ana@example.com")]
    [InlineData("ANA@Example.COM")]
    [InlineData("  Ana@example.com ")]
    public async Task HandleAsync_WhenEmailIsMemberIgnoringCase_ShouldReturnTrue(string email)
    {
        // Arrange
        _memberRepository.ExistsByEmailAsync("ana@example.com", Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await _sut.HandleAsync(new IsHouseholdMemberFeature.Query(email), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenEmailIsNotMember_ShouldReturnFalse()
    {
        // Arrange
        _memberRepository.ExistsByEmailAsync("ana@example.com", Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await _sut.HandleAsync(new IsHouseholdMemberFeature.Query("other@example.com"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandleAsync_WhenEmailIsBlank_ShouldReturnFalseWithoutQuerying(string? email)
    {
        // Act
        var result = await _sut.HandleAsync(new IsHouseholdMemberFeature.Query(email), CancellationToken.None);

        // Assert
        result.Value.Should().BeFalse();
        await _memberRepository.DidNotReceive().ExistsByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
