using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Happymeal.Application.Features.Auth;

/// <summary>Creates opaque refresh tokens and the hash that is stored instead of them.</summary>
public static class RefreshTokenSecret
{
    private const int TokenByteLength = 32;

    /// <summary>A new opaque token: 256 random bits, base64url encoded.</summary>
    public static string Generate()
    {
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenByteLength));
    }

    /// <summary>SHA-256 of the raw token, base64url encoded.</summary>
    public static string Hash(string rawToken)
    {
        return Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
    }
}
