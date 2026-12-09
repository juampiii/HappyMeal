using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Application.Features.Auth;
using Happymeal.Application.Features.Auth.Commands.ExchangeGoogleToken;
using Happymeal.Common.Results;
using Happymeal.Common.Validation;

namespace Happymeal.UnitTests.Application.Features.Auth;

public class ExchangeGoogleTokenCommandHandlerTests
{
    private readonly AuthTestSupport _support = new();
    private readonly IGoogleTokenVerifier _googleTokenVerifier = Substitute.For<IGoogleTokenVerifier>();
    private readonly ExchangeGoogleTokenFeature.Handler _sut;

    public ExchangeGoogleTokenCommandHandlerTests()
    {
        _sut = new ExchangeGoogleTokenFeature.Handler(
            _googleTokenVerifier,
            _support.Members,
            _support.AccessTokenIssuer,
            _support.RefreshTokenSettings,
            _support.UnitOfWork,
            _support.TimeProvider);
    }

    private void GoogleVouchesFor(string email, string? displayName = "Ana")
    {
        _googleTokenVerifier.VerifyAsync("google-token", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new GoogleIdentity(email, displayName)));
    }

    [Fact]
    public async Task HandleAsync_WhenGoogleAccountIsMember_ShouldReturnSession()
    {
        // Arrange
        var member = _support.AddMember();
        GoogleVouchesFor("ana@example.com");

        // Act
        var result = await _sut.HandleAsync(new ExchangeGoogleTokenFeature.Command("google-token"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var session = result.Value;
        session.AccessToken.Should().Be("access-token");
        session.AccessTokenExpiresAt.Should().Be(AuthTestSupport.Now.AddMinutes(15));
        session.RefreshToken.Should().NotBeNullOrWhiteSpace();
        session.RefreshTokenExpiresAt.Should().Be(AuthTestSupport.Now.Add(AuthTestSupport.RefreshLifetime));
        session.Member.Should().Be(new SessionMemberDto("ana@example.com", "Ana"));
        _support.AccessTokenIssuer.Received(1).Issue(member.Id, "ana@example.com", member.HouseholdId, 3);
        await _support.UnitOfWork.Received(1).TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenGoogleAccountIsMember_ShouldStoreHashAndNeverTheRawToken()
    {
        // Arrange
        var member = _support.AddMember();
        GoogleVouchesFor("ana@example.com");

        // Act
        var result = await _sut.HandleAsync(new ExchangeGoogleTokenFeature.Command("google-token"), CancellationToken.None);

        // Assert
        var stored = _support.RefreshTokens.Tokens.Should().ContainSingle().Subject;
        stored.TokenHash.Should().Be(RefreshTokenSecret.Hash(result.Value.RefreshToken));
        stored.TokenHash.Should().NotBe(result.Value.RefreshToken);
        stored.MemberId.Should().Be(member.Id);
        stored.ExpiresOn.Should().Be(AuthTestSupport.Now.Add(AuthTestSupport.RefreshLifetime));
        stored.IsActive(AuthTestSupport.Now).Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_WhenGoogleAccountIsNotMember_ShouldReturnForbiddenAndIssueNothing()
    {
        // Arrange
        GoogleVouchesFor("stranger@example.com");

        // Act
        var result = await _sut.HandleAsync(new ExchangeGoogleTokenFeature.Command("google-token"), CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Forbidden);
        result.Error.Code.Should().Be(AuthErrorCodes.NotMember);
        _support.RefreshTokens.Tokens.Should().BeEmpty();
        _support.AccessTokenIssuer.DidNotReceiveWithAnyArgs().Issue(default, default!, default, default);
        await _support.UnitOfWork.DidNotReceive().TrySaveEntitiesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_WhenGoogleTokenIsInvalid_ShouldReturnUnauthorized()
    {
        // Arrange
        _googleTokenVerifier.VerifyAsync("google-token", Arg.Any<CancellationToken>())
            .Returns(Error.Unauthorized("invalid", AuthErrorCodes.InvalidGoogleToken));

        // Act
        var result = await _sut.HandleAsync(new ExchangeGoogleTokenFeature.Command("google-token"), CancellationToken.None);

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Unauthorized);
        result.Error.Code.Should().Be(AuthErrorCodes.InvalidGoogleToken);
        _support.RefreshTokens.Tokens.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task HandleAsync_WhenIdTokenIsMissing_ShouldReturnRequiredValidationErrorWithoutCallingGoogle(string? idToken)
    {
        // Act
        var result = await _sut.HandleAsync(new ExchangeGoogleTokenFeature.Command(idToken), CancellationToken.None);

        // Assert
        result.Error!.Type.Should().Be(ErrorType.Validation);
        var failure = result.Error.ValidationFailures.Should().ContainSingle().Subject;
        failure.PropertyName.Should().Be("IdToken");
        failure.Code.Should().Be(ValidationErrorCodes.Required);
        await _googleTokenVerifier.DidNotReceive().VerifyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
