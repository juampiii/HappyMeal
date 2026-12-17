using System.Diagnostics;
using OpenTelemetry;

namespace Happymeal.Observability;

/// <summary>
/// Scrubs the tags of finished spans, nothing else. It removes the tags that hold personal data or credentials:
/// captured headers (which include cookies and tokens), the user agent (a raw header value), the address of the
/// caller, query strings and the query or fragment of URLs. Message headers are never captured by the
/// instrumentation; this is the second barrier for the settings that could capture them.
/// It does NOT scrub exception events (<c>RecordException</c> writes the exception type and message on the span):
/// the contract rule is that messages hold no personal data, and the review of what the services log covers it.
/// Log records are handled by <see cref="SensitiveLogRecordProcessor"/>.
/// </summary>
internal sealed class SensitiveDataProcessor : BaseProcessor<Activity>
{
    // The names of the current and the legacy semantic conventions that the instrumentation versions may set.
    private static readonly HashSet<string> _removedTags = new(StringComparer.Ordinal)
    {
        "url.query",
        "http.query",
        "user_agent.original",
        "http.user_agent",
        "client.address",
        "client.port",
        "network.peer.address",
        "net.peer.ip",
        "net.sock.peer.addr"
    };

    private static readonly HashSet<string> _urlTags = new(StringComparer.Ordinal)
    {
        "url.full",
        "url.original",
        "http.url",
        "http.target"
    };

    private static readonly string[] _removedPrefixes =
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
        List<KeyValuePair<string, string>>? urls = null;

        foreach (var tag in data.TagObjects)
        {
            if (_removedTags.Contains(tag.Key) || HasRemovedPrefix(tag.Key))
            {
                (remove ??= []).Add(tag.Key);
            }
            else if (_urlTags.Contains(tag.Key) && tag.Value is string url)
            {
                (urls ??= []).Add(new KeyValuePair<string, string>(tag.Key, url));
            }
        }

        if (remove is not null)
        {
            foreach (var key in remove)
            {
                data.SetTag(key, null);
            }
        }

        if (urls is not null)
        {
            foreach (var (key, url) in urls)
            {
                data.SetTag(key, WithoutQuery(url));
            }
        }
    }

    private static bool HasRemovedPrefix(string key)
    {
        foreach (var prefix in _removedPrefixes)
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
