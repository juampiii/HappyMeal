namespace Happymeal.Infrastructure.Recognition;

/// <summary>
/// Where the recognizer listens. A wrong setting only makes recognition unavailable,
/// so <see cref="BaseAddress"/> is null instead of failing when the client is built.
/// </summary>
internal sealed record RecognizerAddress(Uri? BaseAddress)
{
    public static RecognizerAddress From(string? setting)
    {
        var value = string.IsNullOrWhiteSpace(setting) ? RecognizerServiceExtensions.DefaultBaseUrl : setting;
        var isHttp = Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        return new RecognizerAddress(isHttp ? uri : null);
    }
}
