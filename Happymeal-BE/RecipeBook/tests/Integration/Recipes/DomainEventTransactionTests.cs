using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain;
using Happymeal.Domain.Events;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.IntegrationTests.Recipes;

/// <summary>The extra handler of each test runs after the ones of the API, so a message is already queued.</summary>
/// <remarks>
/// A running dispatcher claims stored messages, which rewrites their rows, so these tests use an API without it.
/// </remarks>
public sealed class DomainEventTransactionTests(IdleDispatcherApiFixture fixture)
    : TestBase(fixture.Api), IClassFixture<IdleDispatcherApiFixture>
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TrySaveEntitiesAsync_WhenAHandlerFails_ShouldReturnItsErrorAndStoreNothing()
    {
        // Arrange
        var error = Error.Conflict("Not allowed.", "tests.notAllowed");
        await using var services = CreateServices((_, _) => Task.FromResult(Result.Failure(error)));
        await using var scope = services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        unitOfWork.RecipeRepository.Add(CreateRecipe());

        // Act
        var result = await unitOfWork.TrySaveEntitiesAsync(CancellationToken);
        var laterSave = await unitOfWork.TrySaveEntitiesAsync(CancellationToken);

        // Assert
        result.Error!.Code.Should().Be("tests.notAllowed");
        result.Error.Type.Should().Be(ErrorType.Conflict);
        laterSave.Value.Should().BeFalse();
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task TrySaveEntitiesAsync_WhenAHandlerThrows_ShouldThrowAndStoreNothing()
    {
        // Arrange
        await using var services = CreateServices((_, _) => throw new TimeoutException("Broken."));
        await using var scope = services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        unitOfWork.RecipeRepository.Add(CreateRecipe());

        // Act
        var save = async () => await unitOfWork.TrySaveEntitiesAsync(CancellationToken);

        // Assert
        await save.Should().ThrowAsync<TimeoutException>();
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task TrySaveEntitiesAsync_WhenAHandlerRaisesAnotherEvent_ShouldDispatchItAndCommitEverythingAtOnce()
    {
        // Arrange
        var recipe = CreateRecipe();
        await using var services = CreateServices((_, _) => Task.FromResult(recipe.Hide()));
        await using var scope = services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        unitOfWork.RecipeRepository.Add(recipe);

        // Act
        var result = await unitOfWork.TrySaveEntitiesAsync(CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = await QueryAsync(db => db.Recipes.SingleAsync(CancellationToken));
        stored.IsHidden.Should().BeTrue();

        // One message for the publication and one for the event that the handler raised.
        var messages = await QueryAsync(db => db.OutboxMessages.ToListAsync(CancellationToken));
        messages.Select(m => m.Type).Should().BeEquivalentTo("recipe.published", "recipe.hidden");

        // The rows written by one transaction have the same xmin.
        var transactions = await QueryAsync(db => db.Database
            .SqlQueryRaw<string>("""
                SELECT xmin::text AS "Value" FROM "Happymeal"."Recipes"
                UNION ALL
                SELECT xmin::text FROM "Happymeal"."OutboxMessages"
                """)
            .ToListAsync(CancellationToken));
        transactions.Distinct().Should().ContainSingle();
    }

    /// <summary>A recipe published before its first save, so that saving it queues a message.</summary>
    private static Recipe CreateRecipe()
    {
        var content = new RecipeParams(
            Name: "Soup",
            Ingredients: [new("Water")],
            Steps: ["Boil"]);
        var recipe = Recipe.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, content).Value;
        recipe.Publish().IsSuccess.Should().BeTrue();

        return recipe;
    }

    private ServiceProvider CreateServices(Func<RecipePublishedDomainEvent, HappymealDbContext, Task<Result>> handle)
    {
        return ServiceHarness.CreateServices(Factory, services =>
            services.AddScoped<IDomainEventHandler<RecipePublishedDomainEvent>>(
                provider => new DelegateHandler(handle, provider.GetRequiredService<HappymealDbContext>())));
    }

    private async Task AssertNothingStoredAsync()
    {
        var recipes = await QueryAsync(db => db.Recipes.CountAsync(CancellationToken));
        var messages = await QueryAsync(db => db.OutboxMessages.CountAsync(CancellationToken));
        recipes.Should().Be(0);
        messages.Should().Be(0);
    }

    private sealed class DelegateHandler(
        Func<RecipePublishedDomainEvent, HappymealDbContext, Task<Result>> handle,
        HappymealDbContext dbContext) : IDomainEventHandler<RecipePublishedDomainEvent>
    {
        public Task<Result> HandleAsync(
            RecipePublishedDomainEvent domainEvent,
            CancellationToken cancellationToken = default)
        {
            return handle(domainEvent, dbContext);
        }
    }
}
