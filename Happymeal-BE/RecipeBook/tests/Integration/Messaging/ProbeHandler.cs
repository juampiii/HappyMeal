using System.Collections.Concurrent;
using System.Diagnostics;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Messaging.Consuming;

namespace Happymeal.IntegrationTests.Messaging;

public sealed record ProbeEvent(string Value) : IIntegrationEvent
{
    public static string MessageType => "tests.probe";

    // Not 1, so a test notices a version that does not come from the type.
    public static int SchemaVersion => 2;
}

/// <summary>What the test tells the handler to do and what the handler saw.</summary>
public sealed class Probe
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public ConcurrentQueue<(IncomingMessage<ProbeEvent> Message, TimeSpan At)> Attempts { get; } = new();

    /// <summary>How many of the first attempts of a message with this value fail.</summary>
    public ConcurrentDictionary<string, int> Failures { get; } = new();

    /// <summary>
    /// How long an attempt of a message with this value takes, and whether it ignores its cancellation.
    /// </summary>
    public ConcurrentDictionary<string, (TimeSpan Duration, bool IgnoresCancellation)> Delays { get; } = new();

    /// <summary>
    /// What happens in the middle of an attempt, before it fails or succeeds. It receives the number of attempts of
    /// the message so far.
    /// </summary>
    public Func<int, CancellationToken, Task> DuringAttempt { get; set; } = (_, _) => Task.CompletedTask;

    /// <summary>The messages whose attempt started to wait, once per attempt.</summary>
    public ConcurrentQueue<Guid> Waits { get; } = new();

    /// <summary>The messages whose waiting attempt was cancelled, once per attempt.</summary>
    public ConcurrentQueue<Guid> Cancellations { get; } = new();

    public IReadOnlyList<TimeSpan> AttemptTimes(Guid messageId)
    {
        return [.. Attempts.Where(attempt => attempt.Message.MessageId == messageId).Select(attempt => attempt.At)];
    }

    public void Record(IncomingMessage<ProbeEvent> message)
    {
        Attempts.Enqueue((message, _clock.Elapsed));
    }
}

public sealed class ProbeHandler(
    ConsumerDbContext context,
    Probe probe) : IMessageHandler<ProbeEvent>
{
    public async Task HandleAsync(
        IncomingMessage<ProbeEvent> message,
        CancellationToken cancellationToken)
    {
        probe.Record(message);
        context.Effects.Add(new Effect { MessageId = message.MessageId, Value = message.Body.Value });
        // Saved before failing, to show that the transaction of the consumer rolls it back.
        await context.SaveChangesAsync(cancellationToken);

        if (probe.Delays.TryGetValue(message.Body.Value, out var delay))
        {
            await WaitAsync(message.MessageId, delay.Duration, delay.IgnoresCancellation, cancellationToken);
        }

        await probe.DuringAttempt(probe.AttemptTimes(message.MessageId).Count, cancellationToken);

        var failures = probe.Failures.GetValueOrDefault(message.Body.Value);
        if (probe.AttemptTimes(message.MessageId).Count <= failures)
        {
            throw new InvalidOperationException($"Failing on purpose for {message.Body.Value}.");
        }
    }

    private async Task WaitAsync(
        Guid messageId,
        TimeSpan duration,
        bool ignoresCancellation,
        CancellationToken cancellationToken)
    {
        // From here on, a cancellation is seen by the wait below and recorded.
        probe.Waits.Enqueue(messageId);
        if (ignoresCancellation)
        {
            await Task.Delay(duration, CancellationToken.None);
            return;
        }

        try
        {
            await Task.Delay(duration, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            probe.Cancellations.Enqueue(messageId);
            throw;
        }
    }
}
