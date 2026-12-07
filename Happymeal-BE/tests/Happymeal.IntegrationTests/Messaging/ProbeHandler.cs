using System.Collections.Concurrent;
using System.Diagnostics;
using Happymeal.Messaging;

namespace Happymeal.IntegrationTests.Messaging;

public sealed record ProbeBody(string Value);

/// <summary>What the test tells the handler to do and what the handler saw.</summary>
public sealed class Probe
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public ConcurrentQueue<(IncomingMessage<ProbeBody> Message, TimeSpan At)> Attempts { get; } = new();

    /// <summary>How many of the first attempts of a message with this value fail.</summary>
    public ConcurrentDictionary<string, int> Failures { get; } = new();

    public IReadOnlyList<TimeSpan> AttemptTimes(Guid messageId)
    {
        return [.. Attempts.Where(attempt => attempt.Message.MessageId == messageId).Select(attempt => attempt.At)];
    }

    public void Record(IncomingMessage<ProbeBody> message)
    {
        Attempts.Enqueue((message, _clock.Elapsed));
    }
}

public sealed class ProbeHandler(
    ConsumerDbContext context,
    Probe probe) : IMessageHandler<ProbeBody>
{
    public async Task HandleAsync(
        IncomingMessage<ProbeBody> message,
        CancellationToken cancellationToken)
    {
        probe.Record(message);
        context.Effects.Add(new Effect { MessageId = message.MessageId, Value = message.Body.Value });
        // Saved before failing, to show that the transaction of the consumer rolls it back.
        await context.SaveChangesAsync(cancellationToken);

        var failures = probe.Failures.GetValueOrDefault(message.Body.Value);
        if (probe.AttemptTimes(message.MessageId).Count <= failures)
        {
            throw new InvalidOperationException($"Failing on purpose for {message.Body.Value}.");
        }
    }
}
