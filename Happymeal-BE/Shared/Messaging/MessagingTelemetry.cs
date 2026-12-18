using System.Diagnostics;
using System.Text;
using Happymeal.Messaging.RabbitMq;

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

    /// <summary>
    /// Reads the <c>traceparent</c> header of a delivery as the context of the publishing span. RabbitMQ.Client returns
    /// a string header as bytes, which are decoded as UTF-8. A missing, null, empty or malformed value, or one of another
    /// type, gives false, so the message is handled without a trace and without an error.
    /// </summary>
    internal static bool TryReadTraceParent(
        IDictionary<string, object?>? headers,
        out ActivityContext context)
    {
        context = default;
        if (headers is null || !headers.TryGetValue(MessagingTopology.TraceParentHeader, out var value))
        {
            return false;
        }

        var traceParent = value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            ReadOnlyMemory<byte> memory => Encoding.UTF8.GetString(memory.Span),
            string text => text,
            _ => null
        };

        return !string.IsNullOrEmpty(traceParent)
            && ActivityContext.TryParse(traceParent, traceState: null, isRemote: true, out context);
    }

    /// <summary>
    /// Marks <paramref name="activity"/> as failed with the type and the message of the exception (no stack trace). The
    /// contract says that a message holds no personal data.
    /// </summary>
    internal static void RecordError(
        Activity? activity,
        Exception exception)
    {
        if (activity is null)
        {
            return;
        }

        var type = exception.GetType().FullName ?? exception.GetType().Name;
        activity.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity.SetTag("error.type", type);
        activity.AddEvent(new ActivityEvent(
            "exception",
            tags: new ActivityTagsCollection
            {
                ["exception.type"] = type,
                ["exception.message"] = exception.Message
            }));
    }
}
