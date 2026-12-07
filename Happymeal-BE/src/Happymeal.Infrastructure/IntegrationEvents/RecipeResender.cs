using Happymeal.Domain.Events;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Happymeal.Infrastructure.IntegrationEvents;

/// <summary>
/// Queues every recipe of every household, hidden ones included, to be published again. It only adds outbox
/// messages, so no recipe changes, and the dispatcher of a running API publishes them.
/// </summary>
public sealed class RecipeResender(
    HappymealDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<RecipeResender> logger)
{
    public async Task ResendAllAsync(CancellationToken cancellationToken = default)
    {
        var recipeIds = await dbContext.Recipes
            .Select(recipe => recipe.Id)
            .ToListAsync(cancellationToken);

        var occurredOn = timeProvider.GetUtcNow();
        dbContext.OutboxMessages.AddRange(recipeIds.Select(
            recipeId => OutboxMessage.Create(new RecipeResendRequestedDomainEvent(recipeId), occurredOn)));
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Queued {Count} recipe(s) to be sent again.", recipeIds.Count);
    }
}
