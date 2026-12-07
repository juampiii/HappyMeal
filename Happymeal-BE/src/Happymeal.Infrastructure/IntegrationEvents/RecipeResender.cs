using System.Data;
using Happymeal.Domain;
using Happymeal.Infrastructure.Database;
using Happymeal.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Happymeal.Infrastructure.IntegrationEvents;

/// <summary>
/// Queues the state of every recipe of every household, hidden ones included, to be published again. It only
/// adds outbox messages, so no recipe changes, and the dispatcher of a running API publishes them.
/// </summary>
public sealed class RecipeResender(
    HappymealDbContext dbContext,
    IOutbox<HappymealDbContext> outbox,
    ICorrelationContext correlationContext,
    TimeProvider timeProvider,
    ILogger<RecipeResender> logger)
{
    public async Task ResendAllAsync(CancellationToken cancellationToken = default)
    {
        using var logScope = logger.BeginCorrelationScope(correlationContext.CorrelationId);

        var recipes = await ReadSnapshotAsync(cancellationToken);

        var occurredOn = timeProvider.GetUtcNow();
        foreach (var recipe in recipes)
        {
            outbox.Add(RecipeChangedMapper.MapToIntegrationEvent(recipe), occurredOn);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Queued {Count} recipe(s) to be sent again (correlation {CorrelationId}).",
            recipes.Count,
            correlationContext.CorrelationId);
    }

    /// <summary>
    /// The recipes are read with several queries. A repeatable read transaction makes all of them see the same
    /// state, so a change committed in between cannot mix two versions in one message.
    /// </summary>
    private Task<List<Recipe>> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        // The retrying execution strategy only accepts a transaction inside a unit that it can run again.
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            async token =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.RepeatableRead,
                    token);

                return await dbContext.Recipes
                    .AsNoTracking()
                    .AsSplitQuery()
                    .ToListAsync(token);
            },
            cancellationToken);
    }
}
