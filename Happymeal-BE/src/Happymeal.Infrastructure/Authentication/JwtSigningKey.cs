using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace Happymeal.Infrastructure.Authentication;

/// <summary>
/// The EC P-256 key pair of the API's access tokens, read from <see cref="JwtOptions.PrivateKey"/>. It is the
/// only place that derives the public key and its identifier. Never log or expose the private key.
/// </summary>
public sealed class JwtSigningKey : IDisposable
{
    public const string Algorithm = SecurityAlgorithms.EcdsaSha256;

    private const string SettingName = $"{JwtOptions.SectionName}:{nameof(JwtOptions.PrivateKey)}";
    private const string ExpectedValue = "an EC P-256 private key, PKCS#8 DER, base64, on one line";

    /// <summary>DER encoding of the object identifier of the P-256 curve, 1.2.840.10045.3.1.7.</summary>
    private static readonly byte[] P256CurveIdentifier = [0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07];

    private readonly ECDsa _privateEcdsa;
    private readonly ECDsa _publicEcdsa;

    public JwtSigningKey(IOptions<JwtOptions> options)
    {
        if (!TryImport(options.Value.PrivateKey, out var privateEcdsa, out var failure))
        {
            throw new InvalidOperationException(failure);
        }

        _privateEcdsa = privateEcdsa;
        var publicParameters = _privateEcdsa.ExportParameters(includePrivateParameters: false);
        _publicEcdsa = ECDsa.Create(publicParameters);

        X = Base64UrlEncoder.Encode(publicParameters.Q.X);
        Y = Base64UrlEncoder.Encode(publicParameters.Q.Y);
        KeyId = ComputeThumbprint(X, Y);
        PrivateKey = CreateSecurityKey(_privateEcdsa, KeyId);
        PublicKey = CreateSecurityKey(_publicEcdsa, KeyId);
    }

    /// <summary>The RFC 7638 SHA-256 thumbprint of the public key, base64url. It is the <c>kid</c> of the tokens.</summary>
    public string KeyId { get; }

    /// <summary>The x coordinate of the public key, base64url.</summary>
    public string X { get; }

    /// <summary>The y coordinate of the public key, base64url.</summary>
    public string Y { get; }

    /// <summary>Signs tokens.</summary>
    public ECDsaSecurityKey PrivateKey { get; }

    /// <summary>Validates tokens. It holds no private key material.</summary>
    public ECDsaSecurityKey PublicKey { get; }

    /// <summary>
    /// Reads the configured private key. When it is unusable, <paramref name="failure"/> names the setting and
    /// never includes its value. The caller disposes <paramref name="key"/>.
    /// </summary>
    internal static bool TryImport(
        string? value,
        [NotNullWhen(true)] out ECDsa? key,
        [NotNullWhen(false)] out string? failure)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            failure = $"'{SettingName}' is not configured. Set it to {ExpectedValue}.";
            return false;
        }

        var buffer = new byte[value.Length];
        if (!Convert.TryFromBase64String(value, buffer, out var length))
        {
            failure = $"'{SettingName}' is not valid base64. Set it to {ExpectedValue}.";
            return false;
        }

        var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportPkcs8PrivateKey(buffer.AsSpan(0, length), out var bytesRead);
            if (bytesRead != length || !UsesP256(ecdsa))
            {
                ecdsa.Dispose();
                failure = $"'{SettingName}' is not a P-256 private key. Set it to {ExpectedValue}.";
                return false;
            }
        }
        catch (CryptographicException)
        {
            ecdsa.Dispose();
            failure = $"'{SettingName}' is not a PKCS#8 EC private key. Set it to {ExpectedValue}.";
            return false;
        }

        key = ecdsa;
        failure = null;
        return true;
    }

    public void Dispose()
    {
        _privateEcdsa.Dispose();
        _publicEcdsa.Dispose();
    }

    private static bool UsesP256(ECDsa ecdsa)
    {
        // Read from the encoded public key because the curve names of ExportParameters differ between platforms.
        var publicKeyInfo = System.Security.Cryptography.X509Certificates.PublicKey.CreateFromSubjectPublicKeyInfo(
            ecdsa.ExportSubjectPublicKeyInfo(),
            out _);
        return publicKeyInfo.EncodedParameters is { } curve && curve.RawData.AsSpan().SequenceEqual(P256CurveIdentifier);
    }

    private static string ComputeThumbprint(
        string x,
        string y)
    {
        // RFC 7638: the required members only, in lexicographic order and without whitespace.
        var canonicalJwk = $$"""{"crv":"P-256","kty":"EC","x":"{{x}}","y":"{{y}}"}""";
        return Base64UrlEncoder.Encode(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalJwk)));
    }

    private static ECDsaSecurityKey CreateSecurityKey(
        ECDsa ecdsa,
        string keyId)
    {
        // The shared provider cache is keyed by key id, so it would outlive this instance and its disposed key.
        return new ECDsaSecurityKey(ecdsa)
        {
            KeyId = keyId,
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
    }
}
