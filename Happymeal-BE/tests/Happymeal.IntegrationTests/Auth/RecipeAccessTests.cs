using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Happymeal.IntegrationTests.Auth;

public class RecipeAccessTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string RecipesRoute = "api/recipes";
    private const string SecretRecipeName = "Secret family stew";

    protected override bool AuthenticateAsMember => false;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private Task SeedAsync(string recipeName)
    {
        var recipe = Recipe.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new RecipeParams(recipeName, null)).Value;
        return SeedAsync(db => db.Recipes.AddAsync(recipe, CancellationToken).AsTask());
    }

    private Task SeedMemberAsync(string email)
    {
        var member = HouseholdMember.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams(email)).Value;
        return SeedAsync(db => db.HouseholdMembers.AddAsync(member, CancellationToken).AsTask());
    }

    private static ECDsa LoadApiKey()
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(HappymealApiFactory.JwtPrivateKey), out _);
        return key;
    }

    private static SigningCredentials CreateEs256Credentials(ECDsa key)
    {
        // Without the shared cache, a signature provider cannot outlive the key it uses.
        var securityKey = new ECDsaSecurityKey(key)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
        return new SigningCredentials(securityKey, SecurityAlgorithms.EcdsaSha256);
    }

    /// <summary>Signs with <paramref name="credentials"/>, or with the API's own key when there are none.</summary>
    private static string MintToken(
        string issuer = "happymeal-tests",
        string audience = "happymeal-tests",
        TimeSpan? lifetime = null,
        string? email = "ana@example.com",
        SigningCredentials? credentials = null)
    {
        using var apiKey = LoadApiKey();
        var now = DateTime.UtcNow;
        var expires = now.Add(lifetime ?? TimeSpan.FromMinutes(5));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = now.AddMinutes(-30),
            NotBefore = now.AddMinutes(-30),
            Expires = expires,
            Claims = new Dictionary<string, object> { ["sub"] = Guid.CreateVersion7().ToString() },
            SigningCredentials = credentials ?? CreateEs256Credentials(apiKey)
        };
        if (email is not null)
        {
            descriptor.Claims["email"] = email;
        }

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private Task<HttpResponseMessage> GetRecipesAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, RecipesRoute);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return Client.SendAsync(request, CancellationToken);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        var text = await response.Content.ReadAsStringAsync(CancellationToken);
        text.Should().NotContain(SecretRecipeName);
        using var body = JsonDocument.Parse(text);
        body.RootElement.GetProperty("code").GetString().Should().Be(code);
        body.RootElement.GetProperty("status").GetInt32().Should().Be((int)status);
    }

    [Fact]
    public async Task GetAllAsync_WhenThereIsNoToken_ShouldReturnUnauthenticatedWithoutRecipeData()
    {
        // Arrange
        await SeedAsync(SecretRecipeName);

        // Act
        var response = await GetRecipesAsync(null);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        response.Headers.WwwAuthenticate.Should().ContainSingle(header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenIsMalformed_ShouldReturnUnauthenticated()
    {
        // Act
        var response = await GetRecipesAsync("not-a-jwt");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenIsExpired_ShouldReturnUnauthenticated()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        var token = MintToken(lifetime: TimeSpan.FromMinutes(-10));

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData("other-issuer", "happymeal-tests")]
    [InlineData("happymeal-tests", "other-audience")]
    public async Task GetAllAsync_WhenTokenHasWrongIssuerOrAudience_ShouldReturnUnauthenticated(
        string issuer,
        string audience)
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        var token = MintToken(issuer, audience);

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenIsSignedWithAnotherEcKey_ShouldReturnUnauthenticated()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = MintToken(credentials: CreateEs256Credentials(otherKey));

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenIsSignedWithHs256_ShouldReturnUnauthenticated()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        // The public key is not a secret, so using it as the HMAC secret is the forgery to reject.
        using var apiKey = LoadApiKey();
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(apiKey.ExportSubjectPublicKeyInfo()),
            SecurityAlgorithms.HmacSha256);
        var token = MintToken(credentials: credentials);

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task GetAllAsync_WhenValidTokenHasNoEmailClaim_ShouldReturnNotMember()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        await SeedAsync(SecretRecipeName);
        var token = MintToken(email: null);

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.notMember");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenIsValidButAccountIsNotMember_ShouldReturnNotMemberWithoutRecipeData()
    {
        // Arrange
        await SeedAsync(SecretRecipeName);

        // Act
        var response = await GetRecipesAsync(Factory.CreateAccessToken("stranger@example.com"));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.notMember");
    }

    [Fact]
    public async Task GetAllAsync_WhenMemberIsRemovedAfterSignIn_ShouldReturnNotMember()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        var token = Factory.CreateAccessToken("ana@example.com");
        (await GetRecipesAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);
        await SeedAsync(async db =>
        {
            var member = await db.HouseholdMembers.SingleAsync(CancellationToken);
            db.HouseholdMembers.Remove(member);
        });

        // Act
        var response = await GetRecipesAsync(token);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.notMember");
    }

    [Fact]
    public async Task GetAllAsync_WhenTokenBelongsToMember_ShouldReturnRecipes()
    {
        // Arrange
        await SeedMemberAsync("ana@example.com");
        await SeedAsync(SecretRecipeName);

        // Act
        var response = await GetRecipesAsync(Factory.CreateAccessToken("Ana@Example.com"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(CancellationToken)).Should().Contain(SecretRecipeName);
    }

    [Fact]
    public async Task HealthAsync_WhenThereIsNoToken_ShouldBeOpen()
    {
        // Act
        var response = await Client.GetAsync("health", CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
