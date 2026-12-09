using Happymeal.API.Dtos;
using Happymeal.Application.Features.Auth;
using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Authentication;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;

namespace Happymeal.IntegrationTests.Auth;

public class AuthEndpointsTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    private const string GoogleRoute = "api/auth/google";
    private const string RefreshRoute = "api/auth/refresh";
    private const string SignOutRoute = "api/auth/sign-out";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private Task SeedMemberAsync(string email)
    {
        var member = HouseholdMember.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams(email)).Value;
        return SeedAsync(db => db.HouseholdMembers.AddAsync(member, CancellationToken).AsTask());
    }

    private async Task<SessionDto> SignInAsync(string email = "ana@example.com", string? displayName = "Ana")
    {
        await SeedMemberAsync(email);
        var response = await Client.PostAsJsonAsync(
            GoogleRoute,
            new GoogleSignInRequestDto(FakeGoogleTokenVerifier.TokenFor(email, displayName)),
            CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        using var body = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(CancellationToken),
            cancellationToken: CancellationToken);
        return body.RootElement.GetProperty("code").GetString();
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenAccountIsMember_ShouldReturnSessionAndStoreOnlyTheHash()
    {
        // Act
        var session = await SignInAsync();

        // Assert
        session.AccessToken.Should().NotBeNullOrWhiteSpace();
        session.RefreshToken.Should().NotBeNullOrWhiteSpace();
        session.Member.Should().Be(new SessionMemberDto("ana@example.com", "Ana"));
        var stored = await QueryAsync(db => db.RefreshTokens.SingleAsync(CancellationToken));
        stored.TokenHash.Should().Be(RefreshTokenSecret.Hash(session.RefreshToken));
        stored.TokenHash.Should().NotBe(session.RefreshToken);
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenAccountIsNotMember_ShouldReturnForbiddenAndStoreNoToken()
    {
        // Act
        var response = await Client.PostAsJsonAsync(
            GoogleRoute,
            new GoogleSignInRequestDto(FakeGoogleTokenVerifier.TokenFor("stranger@example.com")),
            CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadCodeAsync(response)).Should().Be("auth.notMember");
        (await QueryAsync(db => db.RefreshTokens.CountAsync(CancellationToken))).Should().Be(0);
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenGoogleTokenIsInvalid_ShouldReturnUnauthorized()
    {
        // Act
        var response = await Client.PostAsJsonAsync(GoogleRoute, new GoogleSignInRequestDto("not-a-google-token"), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadCodeAsync(response)).Should().Be("auth.invalidGoogleToken");
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenIdTokenIsMissing_ShouldReturnValidationProblem()
    {
        // Act
        var response = await Client.PostAsJsonAsync(GoogleRoute, new GoogleSignInRequestDto(null), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadCodeAsync(response)).Should().Be("validation.failed");
        var body = await response.Content.ReadAsStringAsync(CancellationToken);
        body.Should().Contain("idToken").And.Contain("validation.required");
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsActive_ShouldRotateAndRejectTheOldToken()
    {
        // Arrange
        var session = await SignInAsync();

        // Act
        var refresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);
        var reuse = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var renewed = (await refresh.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
        renewed.RefreshToken.Should().NotBe(session.RefreshToken);
        renewed.Member.Should().Be(new SessionMemberDto("ana@example.com", "Ana"));
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadCodeAsync(reuse)).Should().Be("auth.invalidRefreshToken");
        var newRefresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(renewed.RefreshToken), CancellationToken);
        newRefresh.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task AssertSessionTokenAsync(SessionDto session, int expectedHouseholdSize = 1)
    {
        var member = await QueryAsync(db => db.HouseholdMembers.SingleAsync(CancellationToken));
        var signingKey = Factory.Services.GetRequiredService<JwtSigningKey>();
        var jwt = new JsonWebToken(session.AccessToken);
        jwt.Alg.Should().Be("ES256");
        jwt.Kid.Should().Be(signingKey.KeyId);
        jwt.GetClaim("sub").Value.Should().Be(member.Id.ToString());
        jwt.GetClaim("email").Value.Should().Be(member.Email);
        jwt.GetClaim("household_id").Value.Should().Be(Domain.Household.DefaultId.ToString());
        jwt.GetPayloadValue<int>("household_size").Should().Be(expectedHouseholdSize);
        jwt.GetClaim("household_size").ValueType.Should().Be(ClaimValueTypes.Integer32);
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenHouseholdHasSeveralMembers_ShouldPutTheirCountInTheToken()
    {
        // Arrange
        await SeedMemberAsync("ben@example.com");
        await SeedMemberAsync("cleo@example.com");

        // Act
        var session = await SignInAsync();

        // Assert
        var jwt = new JsonWebToken(session.AccessToken);
        jwt.GetPayloadValue<int>("household_size").Should().Be(3);
        jwt.GetClaim("household_size").ValueType.Should().Be(ClaimValueTypes.Integer32);
    }

    [Fact]
    public async Task RefreshAsync_WhenHouseholdHasSeveralMembers_ShouldPutTheirCountInTheToken()
    {
        // Arrange
        var session = await SignInAsync();
        await SeedMemberAsync("ben@example.com");

        // Act
        var refresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var renewed = (await refresh.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
        new JsonWebToken(renewed.AccessToken).GetPayloadValue<int>("household_size").Should().Be(2);
    }

    [Fact]
    public async Task ExchangeGoogleTokenAsync_WhenAccountIsMember_ShouldReturnAnEs256TokenWithTheHousehold()
    {
        // Act
        var session = await SignInAsync();

        // Assert
        await AssertSessionTokenAsync(session);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsActive_ShouldReturnAnEs256TokenWithTheHousehold()
    {
        // Arrange
        var session = await SignInAsync();

        // Act
        var refresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var renewed = (await refresh.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
        await AssertSessionTokenAsync(renewed);
    }

    [Fact]
    public async Task RefreshAsync_WhenRefreshTokenWasStoredBeforeTheKeyChange_ShouldReturnANewSession()
    {
        // Arrange: only what the database keeps from an earlier sign-in. No access token survives the change.
        const string storedRefreshToken = "refresh-token-issued-before-es256";
        var member = HouseholdMember.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams("ana@example.com")).Value;
        await SeedAsync(db => db.HouseholdMembers.AddAsync(member, CancellationToken).AsTask());
        var refreshToken = RefreshToken.Issue(
            Guid.CreateVersion7(),
            member.Id,
            RefreshTokenSecret.Hash(storedRefreshToken),
            "Ana",
            DateTimeOffset.UtcNow.AddDays(30));
        await SeedAsync(db => db.RefreshTokens.AddAsync(refreshToken, CancellationToken).AsTask());

        // Act
        var refresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(storedRefreshToken), CancellationToken);

        // Assert
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);
        var session = (await refresh.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
        session.RefreshToken.Should().NotBe(storedRefreshToken);
        await AssertSessionTokenAsync(session);
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/recipes");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var recipes = await Client.SendAsync(request, CancellationToken);
        recipes.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsUnknown_ShouldReturnUnauthorized()
    {
        // Act
        var response = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto("unknown"), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ReadCodeAsync(response)).Should().Be("auth.invalidRefreshToken");
    }

    [Fact]
    public async Task RefreshAsync_WhenMemberWasRemoved_ShouldReturnForbidden()
    {
        // Arrange
        var session = await SignInAsync();
        await SeedAsync(async db =>
        {
            var member = await db.HouseholdMembers.SingleAsync(CancellationToken);
            db.HouseholdMembers.Remove(member);
        });

        // Act
        var response = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadCodeAsync(response)).Should().Be("auth.notMember");
    }

    [Fact]
    public async Task RefreshAsync_WhenTokenIsExpired_ShouldReturnUnauthorized()
    {
        // Arrange
        var session = await SignInAsync();
        await SeedAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE \"Happymeal\".\"RefreshTokens\" SET \"ExpiresOn\" = now() - interval '1 day'",
                CancellationToken);
        });

        // Act
        var response = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SignOutAsync_WhenTokenExists_ShouldRevokeItAndBeIdempotent()
    {
        // Arrange
        var session = await SignInAsync();

        // Act
        var first = await Client.PostAsJsonAsync(SignOutRoute, new SignOutRequestDto(session.RefreshToken), CancellationToken);
        var second = await Client.PostAsJsonAsync(SignOutRoute, new SignOutRequestDto(session.RefreshToken), CancellationToken);
        var refresh = await Client.PostAsJsonAsync(RefreshRoute, new RefreshSessionRequestDto(session.RefreshToken), CancellationToken);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NoContent);
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var stored = await QueryAsync(db => db.RefreshTokens.SingleAsync(CancellationToken));
        stored.RevokedOn.Should().NotBeNull();
    }

    [Fact]
    public async Task SignOutAsync_WhenTokenIsUnknown_ShouldReturnNoContent()
    {
        // Act
        var response = await Client.PostAsJsonAsync(SignOutRoute, new SignOutRequestDto("unknown"), CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}
