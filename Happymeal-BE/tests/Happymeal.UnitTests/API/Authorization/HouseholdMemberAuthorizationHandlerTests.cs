using Happymeal.API.Authorization;
using Happymeal.Application.Common.Messaging;
using Happymeal.Application.Features.Household.Queries.IsHouseholdMember;
using Happymeal.Common.Results;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace Happymeal.UnitTests.API.Authorization;

public class HouseholdMemberAuthorizationHandlerTests
{
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly HouseholdMemberAuthorizationHandler _sut;
    private readonly HouseholdMemberRequirement _requirement = new();

    public HouseholdMemberAuthorizationHandlerTests()
    {
        _sut = new HouseholdMemberAuthorizationHandler(_sender);
    }

    private static AuthorizationHandlerContext CreateContext(params Claim[] claims)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
        return new AuthorizationHandlerContext([new HouseholdMemberRequirement()], user, null);
    }

    private void SetupMembership(bool isMember)
    {
        _sender.SendAsync(Arg.Any<IsHouseholdMemberFeature.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(isMember));
    }

    [Fact]
    public async Task HandleAsync_WhenEmailBelongsToMember_ShouldSucceed()
    {
        // Arrange
        SetupMembership(true);
        var context = CreateContext(new Claim("email", "ana@example.com"));

        // Act
        await _sut.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeTrue();
        await _sender.Received(1).SendAsync(
            Arg.Is<IsHouseholdMemberFeature.Query>(query => query.Email == "ana@example.com"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenEmailIsNotMember_ShouldNotSucceed()
    {
        // Arrange
        SetupMembership(false);
        var context = CreateContext(new Claim("email", "bob@example.com"));

        // Act
        await _sut.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_WhenTokenHasNoEmail_ShouldNotSucceedWithoutQueryingMembers()
    {
        // Arrange
        var context = CreateContext(new Claim("sub", Guid.NewGuid().ToString()));

        // Act
        await _sut.HandleAsync(context);

        // Assert
        context.HasSucceeded.Should().BeFalse();
        await _sender.DidNotReceive().SendAsync(
            Arg.Any<IsHouseholdMemberFeature.Query>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenMembershipCheckFails_ShouldThrowInsteadOfDenyingSilently()
    {
        // Arrange
        _sender.SendAsync(Arg.Any<IsHouseholdMemberFeature.Query>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<bool>(Error.Failure("boom")));
        var context = CreateContext(new Claim("email", "ana@example.com"));

        // Act
        var act = () => _sut.HandleAsync(context);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
