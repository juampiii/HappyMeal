using System.Diagnostics;
using OpenTelemetry;

namespace Happymeal.Observability;

/// <summary>
/// Stops the exporters from sending a span of Npgsql that has no parent. A database command outside any trace (the
/// polling of the outbox every two seconds, the handling of a message without a <c>traceparent</c>) would otherwise
/// start a trace of its own, and the traces would fill with one-span roots. A database span under a request, a
/// publishing span or a handling span has a parent and is kept; the spans of every other source are not touched.
/// </summary>
internal sealed class NpgsqlRootSpanProcessor : BaseProcessor<Activity>
{
    // The name of the ActivitySource of Npgsql (Npgsql.OpenTelemetry has no public constant for it).
    internal const string NpgsqlSourceName = "Npgsql";

    public override void OnEnd(Activity data)
    {
        // Not recorded means that no exporter after this processor sends the span (the SDK checks the flag).
        // A remote parent has a parent id too, so only a span that starts a trace is dropped.
        if (data.ParentId is null && data.Source.Name == NpgsqlSourceName)
        {
            data.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
        }
    }
}
