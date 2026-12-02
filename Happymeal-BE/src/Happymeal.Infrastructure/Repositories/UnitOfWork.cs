using Happymeal.Application.Common;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.Results;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain.Base;
using Happymeal.Domain;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Outbox;

namespace Happymeal.Infrastructure.Repositories;

internal sealed class UnitOfWork(
    HappymealDbContext dbContext,
    TimeProvider timeProvider,
    IRecipeRepository recipeRepository,
    IRefreshTokenRepository refreshTokenRepository
) : IUnitOfWork
{
    public IRecipeRepository RecipeRepository => recipeRepository;

    public IRefreshTokenRepository RefreshTokenRepository => refreshTokenRepository;

    public async Task<bool> SaveEntitiesAsync(CancellationToken cancellationToken = default)
    {
        StageDomainEvents();
        return await dbContext.SaveChangesAsync(cancellationToken) > 0;
    }

    public async Task<Result<bool>> TrySaveEntitiesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return Result.Success(await SaveEntitiesAsync(cancellationToken));
        }
        catch (DbUpdateConcurrencyException ex) when (ex.Entries.Count > 0 && ex.Entries.All(entry => entry.Entity is RefreshToken))
        {
            // A refresh token changed between reading and saving: it was used or revoked concurrently.
            dbContext.ChangeTracker.Clear();
            return Error.Unauthorized("The refresh token is not valid.", AuthErrorCodes.InvalidRefreshToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            dbContext.ChangeTracker.Clear();
            return Error.Conflict("Recipe changed concurrently. Reload it and try again.", RecipePersistenceErrorCodes.ConcurrentChange);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            SchemaName: HappymealDbContext.Schema,
            TableName: "Recipes",
            ConstraintName: "IX_Recipes_HouseholdId_Name" or "PK_Recipes"
        } violation)
        {
            dbContext.ChangeTracker.Clear();
            return violation.ConstraintName == "IX_Recipes_HouseholdId_Name"
                ? Error.Conflict("Recipe name already exists.", RecipeErrorCodes.NameAlreadyExists)
                : Error.Conflict("Recipe id already exists.", RecipeErrorCodes.IdAlreadyExists);
        }
    }

    private void StageDomainEvents()
    {
        // An edit to owned elements must also update the root so xmin protects
        // the complete aggregate against a concurrent publication.
        foreach (var entry in dbContext.ChangeTracker.Entries<AggregateRoot>())
        {
            if (entry.State == EntityState.Unchanged && entry.Entity.GetDomainEvents().Count != 0)
            {
                entry.State = EntityState.Modified;
            }
        }

        var domainEvents = dbContext.ChangeTracker
            .Entries<AggregateRoot>()
            .SelectMany(e => e.Entity.PullDomainEvents())
            .ToList();

        if (domainEvents.Count == 0)
        {
            return;
        }

        var occurredOn = timeProvider.GetUtcNow();
        var outboxMessages = domainEvents.Select(domainEvent => OutboxMessage.Create(domainEvent, occurredOn));

        dbContext.OutboxMessages.AddRange(outboxMessages);
    }
}
