using System.Reflection;
using Happymeal.Application.Common;
using Happymeal.Application.Features.Recipes;
using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain.Base;
using Happymeal.Domain;
using Happymeal.Infrastructure.Database;

namespace Happymeal.Infrastructure.Repositories;

internal sealed class UnitOfWork(
    HappymealDbContext dbContext,
    IDomainEventDispatcher domainEventDispatcher,
    IRecipeRepository recipeRepository,
    IRefreshTokenRepository refreshTokenRepository
) : IUnitOfWork
{
    private static readonly MethodInfo DispatchMethod =
        typeof(IDomainEventDispatcher).GetMethod(nameof(IDomainEventDispatcher.DispatchAsync))!;

    public IRecipeRepository RecipeRepository => recipeRepository;

    public IRefreshTokenRepository RefreshTokenRepository => refreshTokenRepository;

    public async Task<Result<bool>> SaveEntitiesAsync(CancellationToken cancellationToken = default)
    {
        // Checked before dispatching, so a handler that saves through here does not dispatch the rest first.
        dbContext.ThrowIfDispatchingDomainEvents();

        var dispatched = await DispatchDomainEventsAsync(cancellationToken);
        if (dispatched.IsFailure)
        {
            return dispatched.Error!;
        }

        return Result.Success(await dbContext.SaveChangesAsync(cancellationToken) > 0);
    }

    public async Task<Result<bool>> TrySaveEntitiesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await SaveEntitiesAsync(cancellationToken);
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

    private async Task<Result> DispatchDomainEventsAsync(CancellationToken cancellationToken)
    {
        var isDispatched = false;
        dbContext.IsDispatchingDomainEvents = true;
        try
        {
            // Handlers can raise more events, so it goes on until no aggregate has one left.
            for (var domainEvents = PullDomainEvents(); domainEvents.Count > 0; domainEvents = PullDomainEvents())
            {
                foreach (var domainEvent in domainEvents)
                {
                    var result = await DispatchAsync(domainEvent, cancellationToken);
                    if (result.IsFailure)
                    {
                        return result;
                    }
                }
            }

            isDispatched = true;
            return Result.Success();
        }
        finally
        {
            dbContext.IsDispatchingDomainEvents = false;

            // Whether a handler failed or threw, a later save must not write half of the change.
            if (!isDispatched)
            {
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private List<DomainEvent> PullDomainEvents()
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

        return [.. dbContext.ChangeTracker
            .Entries<AggregateRoot>()
            .SelectMany(entry => entry.Entity.PullDomainEvents())];
    }

    private Task<Result> DispatchAsync(
        DomainEvent domainEvent,
        CancellationToken cancellationToken)
    {
        var correlationId = Guid.NewGuid();

        return (Task<Result>)DispatchMethod
            .MakeGenericMethod(domainEvent.GetType())
            .Invoke(domainEventDispatcher, [domainEvent, correlationId, cancellationToken])!;
    }
}
