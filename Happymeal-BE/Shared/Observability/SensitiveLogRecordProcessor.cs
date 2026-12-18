using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Happymeal.Observability;

/// <summary>
/// Keeps the content of exceptions out of the logs that leave the service by OTLP. The OTLP exporter writes the
/// message and the whole <c>ToString()</c> of a logged exception (<c>exception.message</c> and
/// <c>exception.stacktrace</c>); both can hold what a library put in them, such as a value from a database error.
/// The record keeps the exception type as <c>exception.type</c>, so a failure can still be told apart. The console
/// provider is not affected, so <c>docker logs</c> still shows the whole exception.
/// It must be the first processor of the logger, because it changes the record that the next ones export.
/// </summary>
internal sealed class SensitiveLogRecordProcessor : BaseProcessor<LogRecord>
{
    internal const string ExceptionTypeKey = "exception.type";

    public override void OnEnd(LogRecord data)
    {
        var exception = data.Exception;
        if (exception is null)
        {
            return;
        }

        List<KeyValuePair<string, object?>> attributes = data.Attributes is { } existing ? [.. existing] : [];
        attributes.Add(new KeyValuePair<string, object?>(ExceptionTypeKey, exception.GetType().FullName));
        data.Attributes = attributes;
        data.Exception = null;
    }
}
