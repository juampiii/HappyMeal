using System.Diagnostics;
using System.Text;
using Happymeal.Messaging.Correlation;
using Happymeal.Messaging.Publishing;
using Happymeal.Messaging.RabbitMq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Happymeal.Messaging.Outbox;

/// <summary>
/// Publishes the pending messages of the outbox of <typeparamref name="TDbContext"/>, at least once. Several
/// instances of a service can run it against the same database. The claim is written for PostgreSQL.
/// </summary>
internal sealed class OutboxDispatcher<TDbContext>(
    IServiceScopeFactory scopeFactory,
    RabbitMqMessagePublisher publisher,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxDispatcher<TDbContext>> logger) : BackgroundService
    where TDbContext : DbContext
{
    private readonly OutboxOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.PollInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await ProcessBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    logger.LogError(exception, "Unhandled error while dispatching outbox messages.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // WaitForNextTickAsync throws on shutdown instead of returning false.
        }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TDbContext>();

        var claimed = await ClaimBatchAsync(context, cancellationToken);
        var unavailableTypes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var message in claimed)
        {
            // What was unavailable for this type would most likely fail again, maybe only after a timeout
            // that holds up the rest. The claim already postpones the message.
            if (unavailableTypes.Contains(message.Type))
            {
                continue;
            }

            var isUnavailable = await ProcessMessageAsync(context, message, cancellationToken);
            if (isUnavailable)
            {
                unavailableTypes.Add(message.Type);
            }
        }
    }

    private async Task<List<OutboxMessage>> ClaimBatchAsync(
        TDbContext context,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var claimCutoff = now - _options.ClaimTimeout;

        var claimed = await context.Set<OutboxMessage>()
            .FromSqlRaw(CreateClaimSql(context), now, claimCutoff, _options.MaxAttempts, _options.BatchSize)
            .AsTracking()
            .ToListAsync(cancellationToken);

        // RETURNING does not keep the order of the subquery
        return [.. claimed.OrderBy(message => message.OccurredOn).ThenBy(message => message.Id)];
    }

    /// <summary>
    /// The table and column names come from the model of the service, so no schema or naming is assumed.
    /// SKIP LOCKED skips rows another instance already holds, so two workers never get the same message.
    /// Messages never claimed go first, so a long backlog of waiting ones does not hold back new work.
    /// </summary>
    private static string CreateClaimSql(TDbContext context)
    {
        var entityType = context.Model.FindEntityType(typeof(OutboxMessage))
            ?? throw new InvalidOperationException(
                $"The model of {typeof(TDbContext).Name} has no outbox. Add it with modelBuilder.AddOutbox().");
        var storeObject = StoreObjectIdentifier.Table(entityType.GetTableName()!, entityType.GetSchema());
        var sqlHelper = context.GetService<ISqlGenerationHelper>();

        var table = sqlHelper.DelimitIdentifier(storeObject.Name, storeObject.Schema);
        var id = Column(nameof(OutboxMessage.Id));
        var claimedAt = Column(nameof(OutboxMessage.ClaimedAt));
        var processedOn = Column(nameof(OutboxMessage.ProcessedOn));
        var attempts = Column(nameof(OutboxMessage.Attempts));
        var occurredOn = Column(nameof(OutboxMessage.OccurredOn));

        return $$"""
            UPDATE {{table}} AS m
            SET {{claimedAt}} = {0}
            WHERE m.{{id}} IN (
                SELECT {{id}}
                FROM {{table}}
                WHERE {{processedOn}} IS NULL
                  AND {{attempts}} < {2}
                  AND ({{claimedAt}} IS NULL OR {{claimedAt}} < {1})
                ORDER BY {{claimedAt}} NULLS FIRST, {{occurredOn}}, {{id}}
                LIMIT {3}
                FOR UPDATE SKIP LOCKED
            )
            RETURNING m.*
            """;

        string Column(string property)
        {
            return sqlHelper.DelimitIdentifier(entityType.FindProperty(property)!.GetColumnName(storeObject)!);
        }
    }

    /// <summary>Returns true when the message waits because the broker cannot take it now.</summary>
    private async Task<bool> ProcessMessageAsync(
        TDbContext context,
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        using var logScope = logger.BeginCorrelationScope(message.CorrelationId);

        // A row without a schema version was not added as an integration event, so it must never leave.
        if (message.SchemaVersion < 1)
        {
            await SetAsideAsync(context, message, "The row is not an integration event.", cancellationToken);
            return false;
        }

        PublishResult published;
        try
        {
            published = await PublishAsync(message, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            await RecordFailureAsync(context, message, exception.Message, cancellationToken);
            return false;
        }

        switch (published.Status)
        {
            case PublishStatus.Published:
                message.MarkProcessed(timeProvider.GetUtcNow());
                await context.SaveChangesAsync(cancellationToken);
                logger.LogInformation(
                    "Outbox message {MessageId} of type {Type} (correlation {CorrelationId}) was published.",
                    message.Id, message.Type, message.CorrelationId);
                return false;
            case PublishStatus.TemporaryFailure:
                await PostponeAsync(context, message, published.Error!, cancellationToken);
                return true;
            default:
                await SetAsideAsync(context, message, published.Error!, cancellationToken);
                return false;
        }
    }

    /// <summary>
    /// Publishes the message inside a publishing span, a child of the context stored with the row, and sends the
    /// context of that span as the <c>traceparent</c> header, so the consumer continues the trace. A row without a
    /// context (or with one that cannot be read) is published without a span and without the header.
    /// </summary>
    private async Task<PublishResult> PublishAsync(
        OutboxMessage message,
        CancellationToken cancellationToken)
    {
        using var activity = StartPublishingSpan(message, out var storedContext);

        // Without a listener there is no span; the stored context still goes on, so the trace is not cut.
        var traceParent = activity is null
            ? MessagingTelemetry.FormatTraceParent(storedContext)
            : MessagingTelemetry.FormatTraceParent(activity);

        try
        {
            var result = await publisher.PublishSerializedAsync(
                new SerializedMessage(
                    MessageId: message.Id,
                    Type: message.Type,
                    SchemaVersion: message.SchemaVersion,
                    CorrelationId: message.CorrelationId,
                    Body: Encoding.UTF8.GetBytes(message.Payload),
                    TraceParent: traceParent),
                cancellationToken);

            if (result.Status != PublishStatus.Published)
            {
                activity?.SetStatus(ActivityStatusCode.Error, result.Error);
            }

            return result;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            activity?.SetTag("error.type", exception.GetType().FullName);
            throw;
        }
    }

    private static Activity? StartPublishingSpan(
        OutboxMessage message,
        out ActivityContext storedContext)
    {
        if (!ActivityContext.TryParse(message.TraceParent, traceState: null, isRemote: true, out storedContext))
        {
            storedContext = default;
            return null;
        }

        var activity = MessagingTelemetry.Source.StartActivity(
            $"{message.Type} publish",
            ActivityKind.Producer,
            storedContext);
        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag("messaging.system", "rabbitmq");
            activity.SetTag("messaging.operation.name", "publish");
            activity.SetTag("messaging.destination.name", MessagingTopology.Exchange);
            activity.SetTag("messaging.rabbitmq.destination.routing_key", message.Type);
            activity.SetTag("messaging.message.id", message.Id.ToString());
        }

        return activity;
    }

    private async Task PostponeAsync(
        TDbContext context,
        OutboxMessage message,
        string error,
        CancellationToken cancellationToken)
    {
        // One poll later than the rest of its batch, so the ones that were not tried come back before it and
        // a message that keeps failing cannot hold them back.
        message.Postpone(error, timeProvider.GetUtcNow() + _options.PollInterval);
        logger.LogWarning(
            "Outbox message {MessageId} of type {Type} (correlation {CorrelationId}) waits to be delivered: {Error}",
            message.Id, message.Type, message.CorrelationId, error);

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task SetAsideAsync(
        TDbContext context,
        OutboxMessage message,
        string error,
        CancellationToken cancellationToken)
    {
        message.RecordFailure(error);
        message.MarkDeadLettered(timeProvider.GetUtcNow());
        logger.LogCritical(
            "Outbox message {MessageId} of type {Type} (correlation {CorrelationId}) can never be delivered: {Error}",
            message.Id, message.Type, message.CorrelationId, error);

        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task RecordFailureAsync(
        TDbContext context,
        OutboxMessage message,
        string error,
        CancellationToken cancellationToken)
    {
        message.RecordFailure(error);

        if (message.Attempts >= _options.MaxAttempts)
        {
            message.MarkDeadLettered(timeProvider.GetUtcNow());
            logger.LogCritical(
                "Outbox message {MessageId} of type {Type} (correlation {CorrelationId}) exhausted {MaxAttempts} attempts: {Error}",
                message.Id, message.Type, message.CorrelationId, _options.MaxAttempts, error);
        }
        else
        {
            logger.LogWarning(
                "Outbox message {MessageId} of type {Type} (correlation {CorrelationId}) failed (attempt {Attempt}/{MaxAttempts}): {Error}",
                message.Id, message.Type, message.CorrelationId, message.Attempts, _options.MaxAttempts, error);
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
