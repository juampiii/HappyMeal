using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Happymeal.Testing;

/// <summary>
/// The fields of a log record that the tests read. The SDK reuses the record itself, so it is copied when it is
/// exported. <see cref="Exception"/> is the exception that the exporters downstream of the shared setup would send.
/// </summary>
public sealed record LoggedRecord(
    ActivityTraceId TraceId,
    ActivitySpanId SpanId,
    string? Category,
    LogLevel Level,
    string? Message,
    Exception? Exception,
    IReadOnlyList<KeyValuePair<string, object?>> Attributes)
{
    /// <summary>Everything the record says as text: its message, its attributes and its exception.</summary>
    public IEnumerable<string> Texts()
    {
        if (Message is not null)
        {
            yield return Message;
        }

        foreach (var attribute in Attributes)
        {
            yield return attribute.Key;
            yield return Convert.ToString(attribute.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        }

        if (Exception is not null)
        {
            yield return Exception.ToString();
        }
    }
}

/// <summary>Keeps the finished spans of the service under test.</summary>
public sealed class InMemorySpanExporter : BaseExporter<Activity>
{
    private readonly List<Activity> _spans = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<Activity> Spans
    {
        get
        {
            lock (_lock)
            {
                return [.. _spans];
            }
        }
    }

    public override ExportResult Export(in Batch<Activity> batch)
    {
        lock (_lock)
        {
            foreach (var activity in batch)
            {
                _spans.Add(activity);
            }
        }

        return ExportResult.Success;
    }
}

/// <summary>Keeps a copy of the log records of the service under test.</summary>
public sealed class InMemoryLogExporter : BaseExporter<LogRecord>
{
    private readonly List<LoggedRecord> _records = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<LoggedRecord> Records
    {
        get
        {
            lock (_lock)
            {
                return [.. _records];
            }
        }
    }

    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        lock (_lock)
        {
            foreach (var record in batch)
            {
                _records.Add(new LoggedRecord(
                    record.TraceId,
                    record.SpanId,
                    record.CategoryName,
                    record.LogLevel,
                    record.FormattedMessage,
                    record.Exception,
                    record.Attributes is null ? [] : [.. record.Attributes]));
            }
        }

        return ExportResult.Success;
    }
}
