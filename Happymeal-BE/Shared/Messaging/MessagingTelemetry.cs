using System.Diagnostics;

namespace Happymeal.Messaging;

/// <summary>
/// The spans of <c>Happymeal.Messaging</c>. A service that exports traces must listen to <see cref="SourceName"/>;
/// the shared observability setup does.
/// </summary>
public static class MessagingTelemetry
{
    /// <summary>Name of the <see cref="ActivitySource"/> of the messaging library.</summary>
    public const string SourceName = "Happymeal.Messaging";

    /// <summary>Length of a W3C <c>traceparent</c>: <c>00-&lt;32 hex&gt;-&lt;16 hex&gt;-&lt;2 hex&gt;</c>.</summary>
    public const int TraceParentLength = 55;

    internal static readonly ActivitySource Source = new(SourceName);

    /// <summary>
    /// The W3C <c>traceparent</c> of <paramref name="activity"/>, with its sampled flag as it is (a trace that is not
    /// sampled travels with flag <c>00</c>, so whoever receives it respects the decision). Null without an activity,
    /// or when its id is not in the W3C format.
    /// </summary>
    internal static string? FormatTraceParent(Activity? activity)
    {
        if (activity is null || activity.IdFormat != ActivityIdFormat.W3C)
        {
            return null;
        }

        return $"00-{activity.TraceId.ToHexString()}-{activity.SpanId.ToHexString()}-{(byte)activity.ActivityTraceFlags:x2}";
    }

    internal static string? FormatTraceParent(ActivityContext context)
    {
        if (context == default)
        {
            return null;
        }

        return $"00-{context.TraceId.ToHexString()}-{context.SpanId.ToHexString()}-{(byte)context.TraceFlags:x2}";
    }
}
