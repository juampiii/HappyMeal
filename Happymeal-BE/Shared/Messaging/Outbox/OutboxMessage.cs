namespace Happymeal.Messaging.Outbox;

/// <summary>
/// An integration event waiting to be published, or the record of what happened to it. The id is the id of
/// the message.
/// </summary>
public sealed class OutboxMessage
{
    public const int MaxTypeLength = 512;
    public const int MaxErrorLength = 2048;

    /// <summary>A W3C <c>traceparent</c> has 55 characters.</summary>
    public const int MaxTraceParentLength = MessagingTelemetry.TraceParentLength;

    public Guid Id { get; private set; }

    /// <summary>Type of the message, which is also its routing key.</summary>
    public string Type { get; private set; } = null!;

    public int SchemaVersion { get; private set; }

    /// <summary>The body of the message as JSON, as it is sent.</summary>
    public string Payload { get; private set; } = null!;

    public DateTimeOffset OccurredOn { get; private set; }
    public DateTimeOffset? ProcessedOn { get; private set; }
    public DateTimeOffset? DeadLetteredOn { get; private set; }
    public DateTimeOffset? ClaimedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? Error { get; private set; }
    public Guid CorrelationId { get; private set; }

    /// <summary>
    /// The W3C <c>traceparent</c> of the activity that added the event (<c>00-&lt;trace id&gt;-&lt;span id&gt;-&lt;flags&gt;</c>),
    /// kept even when the trace is not sampled. Null for rows added without an activity and for rows that existed
    /// before the column; they are published without a trace.
    /// </summary>
    public string? TraceParent { get; private set; }

    internal static OutboxMessage Create(
        string type,
        int schemaVersion,
        string payload,
        Guid correlationId,
        DateTimeOffset occurredOn,
        string? traceParent = null)
    {
        return new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            Type = type,
            SchemaVersion = schemaVersion,
            Payload = payload,
            CorrelationId = correlationId,
            OccurredOn = occurredOn,
            TraceParent = traceParent
        };
    }

    internal void MarkProcessed(DateTimeOffset now)
    {
        ProcessedOn = now;
    }

    internal void RecordFailure(string error)
    {
        Attempts++;
        Error = Truncate(error);
    }

    /// <summary>
    /// Keeps the message pending without using an attempt. It can be claimed again when a claim made at
    /// <paramref name="claimedAt"/> times out.
    /// </summary>
    internal void Postpone(
        string error,
        DateTimeOffset claimedAt)
    {
        Error = Truncate(error);
        ClaimedAt = claimedAt;
    }

    internal void MarkDeadLettered(DateTimeOffset now)
    {
        ProcessedOn = now;
        DeadLetteredOn = now;
    }

    private static string Truncate(string value)
    {
        return value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
    }

    // Required by EF Core
    private OutboxMessage()
    {
    }
}
