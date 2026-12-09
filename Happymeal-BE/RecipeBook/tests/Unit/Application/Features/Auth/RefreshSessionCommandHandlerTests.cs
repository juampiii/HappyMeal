using Happymeal.Application.Common;
using Happymeal.Application.Features.Auth;
using Happymeal.Application.Features.Auth.Commands.RefreshSession;
using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.UnitTests.Application.Features.Auth;

public class RefreshSessionCommandHandlerTests
{
    private const string RawToken = "raw-refresh-token";

    private readonly AuthTestSupport _support = new();
    private readonly RefreshSessionFeature.Handler _sut;

    public RefreshSessionCommandHandlerTests()
    {
        _sut = new RefreshSessionFeature.Handler(
            _support.Members,
            _support.AccessTokenIssuer,
            _support.RefreshTokenSettings,
            _support.UnitOfWork,
            _support.TimeProvider);
    }

    [Fact]
    public async Task HandleAsync_WhenTokenIsActive_ShouldRotateAndReturnNewSession()
    {
        // Arrange
        var member = _support.AddMember();
        var oldToken = _support.AddRefreshToken(RawToken, member.Id, "Ana");

        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AccessToken.Should().Be("access-token");
        result.Value.RefreshToken.Should().NotBe(RawToken);
        result.Value.Member.Should().Be(new SessionMemberDto("ana@example.com", "Ana"));
        oldToken.UsedOn.Should().Be(AuthTestSupport.Now);
        oldToken.IsActive(AuthTestSupport.Now).Should().BeFalse();
        _support.RefreshTokens.Tokens.Should().HaveCount(2);
        var newToken = _support.RefreshTokens.Tokens.Single(token => token != oldToken);
        newToken.TokenHash.Should().Be(RefreshTokenSecret.Hash(result.Value.RefreshToken));
        newToken.IsActive(AuthTestSupport.Now).Should().BeTrue();
        await _support.UnitOfWork.Received(1).TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenRotatedTokenIsPresentedAgain_ShouldReturnInvalidRefreshToken()
    {
        // Arrange
        var member = _support.AddMember();
        _support.AddRefreshToken(RawToken, member.Id);
        await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Act
        var reuse = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        AssertInvalidRefreshToken(reuse);
        _support.RefreshTokens.Tokens.Should().HaveCount(2);
    }

    [Fact]
    public async Task HandleAsync_WhenTokenIsUnknown_ShouldReturnInvalidRefreshToken()
    {
        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command("unknown"), CancellationToken.None);

        // Assert
        AssertInvalidRefreshToken(result);
        await _support.UnitOfWork.DidNotReceive().TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenTokenIsExpired_ShouldReturnInvalidRefreshToken()
    {
        // Arrange
        var member = _support.AddMember();
        _support.AddRefreshToken(RawToken, member.Id, lifetime: TimeSpan.FromDays(1));
        _support.TimeProvider.Now = AuthTestSupport.Now.AddDays(2);

        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        AssertInvalidRefreshToken(result);
    }

    [Fact]
    public async Task HandleAsync_WhenTokenIsRevoked_ShouldReturnInvalidRefreshToken()
    {
        // Arrange
        var member = _support.AddMember();
        var token = _support.AddRefreshToken(RawToken, member.Id);
        token.Revoke(AuthTestSupport.Now);

        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        AssertInvalidRefreshToken(result);
        _support.RefreshTokens.Tokens.Should().ContainSingle();
    }

    [Fact]
    public async Task HandleAsync_WhenMemberWasRemoved_ShouldReturnForbiddenAndKeepSessionUnissued()
    {
        // Arrange
        var token = _support.AddRefreshToken(RawToken, Guid.CreateVersion7());

        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Forbidden);
        result.Error.Code.Should().Be(AuthErrorCodes.NotMember);
        token.UsedOn.Should().BeNull();
        _support.RefreshTokens.Tokens.Should().ContainSingle();
        _support.AccessTokenIssuer.DidNotReceiveWithAnyArgs().Issue(default, default!, default, default);
    }

    [Fact]
    public async Task HandleAsync_WhenSaveReportsConcurrentUse_ShouldReturnInvalidRefreshToken()
    {
        // Arrange
        var member = _support.AddMember();
        _support.AddRefreshToken(RawToken, member.Id);
        _support.UnitOfWork.TrySaveEntitiesAsync(Arg.Any<CancellationToken>())
            .Returns(Error.Unauthorized("used", AuthErrorCodes.InvalidRefreshToken));

        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(RawToken), CancellationToken.None);

        // Assert
        AssertInvalidRefreshToken(result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task HandleAsync_WhenRefreshTokenIsMissing_ShouldReturnRequiredValidationError(string? refreshToken)
    {
        // Act
        var result = await _sut.HandleAsync(new RefreshSessionFeature.Command(refreshToken), CancellationToken.None);

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Validation);
        var failure = result.Error.ValidationFailures.Should().ContainSingle().Subject;
        failure.PropertyName.Should().Be("RefreshToken");
        failure.Code.Should().Be(ValidationErrorCodes.Required);
    }

    private static void AssertInvalidRefreshToken(Result<SessionDto> result)
    {
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Unauthorized);
        result.Error.Code.Should().Be(AuthErrorCodes.InvalidRefreshToken);
    }
}
