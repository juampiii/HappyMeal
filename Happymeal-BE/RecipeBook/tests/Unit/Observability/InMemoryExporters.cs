using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Happymeal.UnitTests.Observability;

/// <summary>The fields of a log record that the tests read; the SDK reuses the record itself.</summary>
internal sealed record LoggedRecord(
    ActivityTraceId TraceId,
    ActivitySpanId SpanId,
    string? Message);

/// <summary>Keeps the finished spans of the service under test.</summary>
internal sealed class InMemorySpanExporter : BaseExporter<Activity>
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
internal sealed class InMemoryLogExporter : BaseExporter<LogRecord>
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
                _records.Add(new LoggedRecord(record.TraceId, record.SpanId, record.FormattedMessage));
            }
        }

        return ExportResult.Success;
    }
}
