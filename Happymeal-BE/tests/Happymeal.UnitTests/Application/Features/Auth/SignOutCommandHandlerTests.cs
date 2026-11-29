using Happymeal.Application.Common;
using Happymeal.Application.Features.Auth.Commands.SignOut;
using Happymeal.Common.Results;

namespace Happymeal.UnitTests.Application.Features.Auth;

public class SignOutCommandHandlerTests
{
    private const string RawToken = "raw-refresh-token";

    private readonly AuthTestSupport _support = new();
    private readonly SignOutFeature.Handler _sut;

    public SignOutCommandHandlerTests()
    {
        _sut = new SignOutFeature.Handler(_support.UnitOfWork, _support.TimeProvider);
    }

    [Fact]
    public async Task HandleAsync_WhenTokenExists_ShouldRevokeIt()
    {
        // Arrange
        var token = _support.AddRefreshToken(RawToken, Guid.CreateVersion7());

        // Act
        var result = await _sut.HandleAsync(new SignOutFeature.Command(RawToken), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        token.RevokedOn.Should().Be(AuthTestSupport.Now);
        token.IsActive(AuthTestSupport.Now).Should().BeFalse();
        await _support.UnitOfWork.Received(1).TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenTokenIsUnknown_ShouldSucceedWithoutSaving()
    {
        // Act
        var result = await _sut.HandleAsync(new SignOutFeature.Command("unknown"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _support.UnitOfWork.DidNotReceive().TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenCalledTwice_ShouldSucceedAndKeepFirstRevocationTime()
    {
        // Arrange
        var token = _support.AddRefreshToken(RawToken, Guid.CreateVersion7());
        await _sut.HandleAsync(new SignOutFeature.Command(RawToken), CancellationToken.None);
        _support.TimeProvider.Now = AuthTestSupport.Now.AddHours(1);

        // Act
        var secondResult = await _sut.HandleAsync(new SignOutFeature.Command(RawToken), CancellationToken.None);

        // Assert
        secondResult.IsSuccess.Should().BeTrue();
        token.RevokedOn.Should().Be(AuthTestSupport.Now);
        await _support.UnitOfWork.Received(1).TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenSaveReportsConcurrentRotation_ShouldStillSucceed()
    {
        // Arrange
        _support.AddRefreshToken(RawToken, Guid.CreateVersion7());
        _support.UnitOfWork.TrySaveEntitiesAsync(Arg.Any<CancellationToken>())
            .Returns(Error.Unauthorized("used", AuthErrorCodes.InvalidRefreshToken));

        // Act
        var result = await _sut.HandleAsync(new SignOutFeature.Command(RawToken), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenRefreshTokenIsMissing_ShouldReturnValidationError()
    {
        // Act
        var result = await _sut.HandleAsync(new SignOutFeature.Command(null), CancellationToken.None);

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Validation);
    }
}
