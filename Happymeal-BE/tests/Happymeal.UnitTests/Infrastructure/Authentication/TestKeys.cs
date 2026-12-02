using System.Security.Cryptography;

namespace Happymeal.UnitTests.Infrastructure.Authentication;

/// <summary>Keys generated at run time, so that no private key is committed.</summary>
internal static class TestKeys
{
    public static string CreatePrivateKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    }
}
