using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.IdentityModel.Tokens;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace Happymeal.IntegrationTests.Auth;

public class KeyDocumentsEndpointsTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    private const string DiscoveryRoute = ".well-known/openid-configuration";
    private const string KeySetRoute = ".well-known/jwks.json";

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(CancellationToken));
    }

    private static IEnumerable<string> PropertyNames(JsonElement element)
    {
        return element.EnumerateObject().Select(property => property.Name);
    }

    [Theory]
    [InlineData("http://localhost")]
    [InlineData("https://happymeal-api:8443")]
    public async Task GetOpenIdConfiguration_WhenAnonymous_ShouldPointToTheKeySetOnTheRequestedHost(string address)
    {
        // Act
        var response = await Client.GetAsync($"{address}/{DiscoveryRoute}", CancellationToken);

        // Assert
        using var document = await ReadJsonAsync(response);
        var root = document.RootElement;
        PropertyNames(root).Should().BeEquivalentTo("issuer", "jwks_uri", "id_token_signing_alg_values_supported");
        root.GetProperty("issuer").GetString().Should().Be("happymeal-tests");
        root.GetProperty("jwks_uri").GetString().Should().Be($"{address}/{KeySetRoute}");
        root.GetProperty("id_token_signing_alg_values_supported").EnumerateArray()
            .Select(algorithm => algorithm.GetString())
            .Should().Equal("ES256");
    }

    [Fact]
    public async Task GetKeySet_WhenAnonymous_ShouldReturnOnlyThePublicPartOfTheCurrentKey()
    {
        // Arrange
        using var configuredKey = ECDsa.Create();
        configuredKey.ImportPkcs8PrivateKey(Convert.FromBase64String(HappymealApiFactory.JwtPrivateKey), out _);
        var parameters = configuredKey.ExportParameters(includePrivateParameters: true);
        var publicJwk = new JsonWebKey
        {
            Kty = "EC",
            Crv = "P-256",
            X = Base64UrlEncoder.Encode(parameters.Q.X),
            Y = Base64UrlEncoder.Encode(parameters.Q.Y)
        };

        // Act
        var response = await Client.GetAsync(KeySetRoute, CancellationToken);

        // Assert
        using var document = await ReadJsonAsync(response);
        PropertyNames(document.RootElement).Should().Equal("keys");
        var key = document.RootElement.GetProperty("keys").EnumerateArray().Should().ContainSingle().Subject;
        PropertyNames(key).Should().BeEquivalentTo("kty", "crv", "x", "y", "kid", "use", "alg");
        key.GetProperty("kty").GetString().Should().Be("EC");
        key.GetProperty("crv").GetString().Should().Be("P-256");
        key.GetProperty("x").GetString().Should().Be(publicJwk.X);
        key.GetProperty("y").GetString().Should().Be(publicJwk.Y);
        key.GetProperty("kid").GetString().Should().Be(Base64UrlEncoder.Encode(publicJwk.ComputeJwkThumbprint()));
        key.GetProperty("use").GetString().Should().Be("sig");
        key.GetProperty("alg").GetString().Should().Be("ES256");
        document.RootElement.GetRawText().Should().NotContain(Base64UrlEncoder.Encode(parameters.D));
    }
}
