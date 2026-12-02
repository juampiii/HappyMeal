using Happymeal.API.Dtos;
using Happymeal.Application.Features.Auth;
using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Authentication;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Happymeal.IntegrationTests.Auth;

/// <summary>
/// Proves that a service which only knows the address of the API accepts its sessions and nothing else.
/// The API of these tests uses the contract's audience, which the checker has fixed. It keeps the issuer of the
/// test settings, which the checker can only learn from the discovery document.
/// </summary>
public class SessionCheckerTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    private const string Issuer = "happymeal-tests";
    private const string Audience = "happymeal";
    private const string FirstEmail = "ana@example.com";
    private const string SecondEmail = "luis@example.com";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private WebApplicationFactory<Program> StartApi(string? privateKey = null)
    {
        var api = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:Jwt:Audience", Audience);
            builder.UseSetting("Authentication:Jwt:PrivateKey", privateKey ?? HappymealApiFactory.JwtPrivateKey);
        });
        _ = api.Server;
        return api;
    }

    private async Task<Guid> SeedMemberAsync(string email)
    {
        var member = HouseholdMember.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams(email)).Value;
        await SeedAsync(db => db.HouseholdMembers.AddAsync(member, CancellationToken).AsTask());
        return member.Id;
    }

    private static async Task<SessionDto> SignInAsync(
        WebApplicationFactory<Program> api,
        string email)
    {
        using var client = api.CreateClient();
        var response = await client.PostAsJsonAsync(
            "api/auth/google",
            new GoogleSignInRequestDto(FakeGoogleTokenVerifier.TokenFor(email)),
            CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<SessionDto>(CancellationToken))!;
    }

    /// <summary>Builds a token with the claims of a real session, so that only the given values can make it bad.</summary>
    private static string CreateToken(
        SecurityKey signingKey,
        DateTime expiresAt)
    {
        var issuedAt = expiresAt.AddMinutes(-15);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = issuedAt,
            NotBefore = issuedAt,
            Expires = expiresAt,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = Guid.CreateVersion7().ToString(),
                ["email"] = FirstEmail,
                ["household_id"] = Domain.Household.DefaultId.ToString()
            },
            SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.EcdsaSha256)
        });
    }

    private static string ReplaceHousehold(
        string accessToken,
        Guid householdId)
    {
        var parts = accessToken.Split('.');
        var payload = JsonNode.Parse(Base64UrlEncoder.Decode(parts[1]))!;
        payload["household_id"] = householdId.ToString();
        parts[1] = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        return string.Join('.', parts);
    }

    /// <summary>
    /// The checker rejects the first token with an unknown key id and reads the keys again in the background, so
    /// the token is accepted on a later attempt.
    /// </summary>
    private static async Task<HttpStatusCode> CheckUntilAcceptedAsync(
        SessionCheckerService checker,
        string accessToken)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            using var response = await checker.CheckAsync(accessToken);
            if (response.StatusCode == HttpStatusCode.OK || DateTime.UtcNow > deadline)
            {
                return response.StatusCode;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), CancellationToken);
        }
    }

    [Fact]
    public async Task CheckAsync_WhenEachMemberSignedIn_ShouldReadTheSameHouseholdAndEachMember()
    {
        // Arrange
        var firstMemberId = await SeedMemberAsync(FirstEmail);
        var secondMemberId = await SeedMemberAsync(SecondEmail);
        using var api = StartApi();
        var firstSession = await SignInAsync(api, FirstEmail);
        var secondSession = await SignInAsync(api, SecondEmail);
        var network = new InMemoryApiNetwork(api.Server);
        await using var checker = await SessionCheckerService.StartAsync(InMemoryApiNetwork.ApiAddress, network);

        // Act
        var firstResponse = await checker.CheckAsync(firstSession.AccessToken);
        var secondResponse = await checker.CheckAsync(secondSession.AccessToken);

        // Assert
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        secondResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var first = await firstResponse.Content.ReadFromJsonAsync<CheckedSession>(CancellationToken);
        var second = await secondResponse.Content.ReadFromJsonAsync<CheckedSession>(CancellationToken);
        first.Should().Be(new CheckedSession(firstMemberId, FirstEmail, Domain.Household.DefaultId));
        second.Should().Be(new CheckedSession(secondMemberId, SecondEmail, Domain.Household.DefaultId));
        network.RequestedUris.Should().Equal(
            "http://happymeal-api:8080/.well-known/openid-configuration",
            "http://happymeal-api:8080/.well-known/jwks.json");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CheckAsync_WhenTokenIsSignedWithAnotherKey_ShouldRejectIt(bool claimsTheApiKeyId)
    {
        // Arrange
        using var api = StartApi();
        var apiKey = api.Services.GetRequiredService<JwtSigningKey>();
        using var otherEcdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var otherKey = new ECDsaSecurityKey(otherEcdsa)
        {
            KeyId = claimsTheApiKeyId ? apiKey.KeyId : "another-key",
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
        var expiresAt = DateTime.UtcNow.AddMinutes(15);
        await using var checker = await SessionCheckerService.StartAsync(
            InMemoryApiNetwork.ApiAddress,
            new InMemoryApiNetwork(api.Server));

        // Act
        var genuine = await checker.CheckAsync(CreateToken(apiKey.PrivateKey, expiresAt));
        var forged = await checker.CheckAsync(CreateToken(otherKey, expiresAt));

        // Assert
        genuine.StatusCode.Should().Be(HttpStatusCode.OK);
        forged.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CheckAsync_WhenTokenWasAltered_ShouldRejectIt()
    {
        // Arrange
        await SeedMemberAsync(FirstEmail);
        using var api = StartApi();
        var session = await SignInAsync(api, FirstEmail);
        var altered = ReplaceHousehold(session.AccessToken, Guid.CreateVersion7());
        await using var checker = await SessionCheckerService.StartAsync(
            InMemoryApiNetwork.ApiAddress,
            new InMemoryApiNetwork(api.Server));

        // Act
        var original = await checker.CheckAsync(session.AccessToken);
        var response = await checker.CheckAsync(altered);

        // Assert
        original.StatusCode.Should().Be(HttpStatusCode.OK);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CheckAsync_WhenTokenIsExpired_ShouldRejectIt()
    {
        // Arrange
        using var api = StartApi();
        var apiKey = api.Services.GetRequiredService<JwtSigningKey>();
        var expired = CreateToken(apiKey.PrivateKey, DateTime.UtcNow.AddMinutes(-1));
        await using var checker = await SessionCheckerService.StartAsync(
            InMemoryApiNetwork.ApiAddress,
            new InMemoryApiNetwork(api.Server));

        // Act
        var response = await checker.CheckAsync(expired);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Contain("expired");
    }

    [Fact]
    public async Task CheckAsync_WhenApiKeyWasReplaced_ShouldAcceptNewTokensAndRejectOldOnesAfterARestart()
    {
        // Arrange
        await SeedMemberAsync(FirstEmail);
        using var oldApi = StartApi();
        var oldSession = await SignInAsync(oldApi, FirstEmail);
        var network = new InMemoryApiNetwork(oldApi.Server);
        var refreshInterval = TimeSpan.FromSeconds(1);
        var checker = await SessionCheckerService.StartAsync(InMemoryApiNetwork.ApiAddress, network, refreshInterval);
        try
        {
            var beforeReplacement = await checker.CheckAsync(oldSession.AccessToken);
            beforeReplacement.StatusCode.Should().Be(HttpStatusCode.OK);

            using var newEcdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var newApi = StartApi(Convert.ToBase64String(newEcdsa.ExportPkcs8PrivateKey()));
            network.ReplaceApi(newApi.Server);
            var newSession = await SignInAsync(newApi, FirstEmail);

            // Act: first without restarting the checker, then after restarting it.
            var newTokenWithoutRestart = await CheckUntilAcceptedAsync(checker, newSession.AccessToken);
            await checker.DisposeAsync();
            checker = await SessionCheckerService.StartAsync(InMemoryApiNetwork.ApiAddress, network, refreshInterval);
            var oldTokenAfterRestart = await checker.CheckAsync(oldSession.AccessToken);
            var newTokenAfterRestart = await checker.CheckAsync(newSession.AccessToken);

            // Assert
            newTokenWithoutRestart.Should().Be(HttpStatusCode.OK);
            oldTokenAfterRestart.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            newTokenAfterRestart.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            await checker.DisposeAsync();
        }
    }
}
