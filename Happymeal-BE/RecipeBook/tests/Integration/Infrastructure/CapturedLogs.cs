using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Happymeal.IntegrationTests.Infrastructure;

/// <summary>Keeps what a host logs, with the scopes that were open, as a provider that includes them shows it.</summary>
public sealed class CapturedLogs : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    private ConcurrentQueue<(LogLevel Level, string Message, IReadOnlyList<string> Scopes, Exception? Exception)> Entries { get; } = new();

    /// <summary>Whether a message with this text was logged inside the scope of the correlation id.</summary>
    public bool Contains(
        string text,
        Guid correlationId)
    {
        return Entries.Any(entry => entry.Message.Contains(text, StringComparison.Ordinal)
            && entry.Scopes.Contains($"CorrelationId:{correlationId}"));
    }

    /// <summary>Whether an error with this text was logged inside the scope of the correlation id.</summary>
    public bool ContainsError(
        string text,
        Guid correlationId)
    {
        return Entries.Any(entry => entry.Level == LogLevel.Error
            && entry.Message.Contains(text, StringComparison.Ordinal)
            && entry.Scopes.Contains($"CorrelationId:{correlationId}"));
    }

    /// <summary>The level of each entry with this text, in order, and whether it carries an exception.</summary>
    public IReadOnlyList<(LogLevel Level, bool HasException)> EntriesWith(string text)
    {
        return
        [
            .. Entries.Where(entry => entry.Message.Contains(text, StringComparison.Ordinal))
                .Select(entry => (entry.Level, entry.Exception is not null))
        ];
    }

    /// <summary>Every entry logged so far, with its level, whatever its category or scope.</summary>
    public IReadOnlyList<string> All()
    {
        return [.. Entries.Select(entry => $"{entry.Level}: {entry.Message}")];
    }

    public ILogger CreateLogger(string categoryName)
    {
        return new Logger(this);
    }

    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
        _scopes = scopeProvider;
    }

    public void Dispose()
    {
    }

    private sealed class Logger(CapturedLogs logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return logs._scopes.Push(state);
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            List<string> scopes = [];
            logs._scopes.ForEachScope((scope, list) => list.Add($"{scope}"), scopes);
            logs.Entries.Enqueue((logLevel, formatter(state, exception), scopes, exception));
        }
    }
}
