using Google.Apis.Auth;
using Happymeal.Application.Common;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.Results;
using Happymeal.Infrastructure.Authentication;
using Microsoft.Extensions.Options;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

public class GoogleTokenVerifierTests
{
    private const string ClientId = "client-id.apps.googleusercontent.com";

    private readonly IGoogleJwtValidator _validator = Substitute.For<IGoogleJwtValidator>();
    private readonly GoogleTokenVerifier _sut;

    public GoogleTokenVerifierTests()
    {
        _sut = new GoogleTokenVerifier(
            _validator,
            Options.Create(new GoogleAuthenticationOptions { ClientId = ClientId }));
    }

    [Fact]
    public async Task VerifyAsync_ValidToken_ReturnsVerifiedEmailAndName()
    {
        _validator.ValidateAsync("token", ClientId, Arg.Any<CancellationToken>())
            .Returns(new GoogleJsonWebSignature.Payload
            {
                Email = "ana@example.com",
                EmailVerified = true,
                Name = "Ana"
            });

        var result = await _sut.VerifyAsync("token", TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
        result.Value.Email.Should().Be("ana@example.com");
        result.Value.DisplayName.Should().Be("Ana");
    }

    [Fact]
    public async Task VerifyAsync_TokenRejectedByGoogleValidation_FailsWithInvalidGoogleToken()
    {
        _validator.ValidateAsync("token", ClientId, Arg.Any<CancellationToken>())
            .Returns<GoogleJsonWebSignature.Payload>(_ => throw new InvalidJwtException("tampered, expired or wrong audience"));

        var result = await _sut.VerifyAsync("token", TestContext.Current.CancellationToken);

        AssertInvalidGoogleToken(result);
    }

    [Fact]
    public async Task VerifyAsync_UnverifiedEmail_FailsWithInvalidGoogleToken()
    {
        _validator.ValidateAsync("token", ClientId, Arg.Any<CancellationToken>())
            .Returns(new GoogleJsonWebSignature.Payload
            {
                Email = "ana@example.com",
                EmailVerified = false
            });

        var result = await _sut.VerifyAsync("token", TestContext.Current.CancellationToken);

        AssertInvalidGoogleToken(result);
    }

    [Fact]
    public async Task VerifyAsync_MissingEmail_FailsWithInvalidGoogleToken()
    {
        _validator.ValidateAsync("token", ClientId, Arg.Any<CancellationToken>())
            .Returns(new GoogleJsonWebSignature.Payload { EmailVerified = true });

        var result = await _sut.VerifyAsync("token", TestContext.Current.CancellationToken);

        AssertInvalidGoogleToken(result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task VerifyAsync_BlankToken_FailsWithoutCallingGoogle(string idToken)
    {
        var result = await _sut.VerifyAsync(idToken, TestContext.Current.CancellationToken);

        AssertInvalidGoogleToken(result);
        await _validator.DidNotReceive()
            .ValidateAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyAsync_ClientIdNotConfigured_Throws()
    {
        var sut = new GoogleTokenVerifier(
            _validator,
            Options.Create(new GoogleAuthenticationOptions()));

        var act = () => sut.VerifyAsync("token", TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static void AssertInvalidGoogleToken(Result<GoogleIdentity> result)
    {
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Unauthorized);
        result.Error.Code.Should().Be(AuthErrorCodes.InvalidGoogleToken);
    }
}
