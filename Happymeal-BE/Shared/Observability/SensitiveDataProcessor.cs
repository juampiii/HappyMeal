using System.Diagnostics;
using OpenTelemetry;

namespace Happymeal.Observability;

/// <summary>
/// Keeps request data that may hold personal data or credentials out of the spans: captured headers (which
/// include cookies and tokens), query strings and the query part of full URLs. Message headers are never
/// captured by the instrumentation; this is the second barrier for the settings that could capture them.
/// </summary>
internal sealed class SensitiveDataProcessor : BaseProcessor<Activity>
{
    private const string QueryTag = "url.query";
    private const string FullUrlTag = "url.full";
    private const string LegacyQueryTag = "http.query";
    private const string LegacyUrlTag = "http.url";

    private static readonly string[] HeaderPrefixes =
    [
        "http.request.header.",
        "http.response.header.",
        "http.request.cookie",
        "messaging.header.",
        "db.query.parameter."
    ];

    public override void OnEnd(Activity data)
    {
        List<string>? remove = null;
        string? fullUrl = null;
        string? legacyUrl = null;

        foreach (var tag in data.TagObjects)
        {
            if (tag.Key is QueryTag or LegacyQueryTag || HasHeaderPrefix(tag.Key))
            {
                (remove ??= []).Add(tag.Key);
            }
            else if (tag.Key == FullUrlTag)
            {
                fullUrl = tag.Value as string;
            }
            else if (tag.Key == LegacyUrlTag)
            {
                legacyUrl = tag.Value as string;
            }
        }

        if (remove is not null)
        {
            foreach (var key in remove)
            {
                data.SetTag(key, null);
            }
        }

        if (fullUrl is not null)
        {
            data.SetTag(FullUrlTag, WithoutQuery(fullUrl));
        }

        if (legacyUrl is not null)
        {
            data.SetTag(LegacyUrlTag, WithoutQuery(legacyUrl));
        }
    }

    private static bool HasHeaderPrefix(string key)
    {
        foreach (var prefix in HeaderPrefixes)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string WithoutQuery(string url)
    {
        var end = url.IndexOfAny(['?', '#']);
        return end < 0 ? url : url[..end];
    }
}
