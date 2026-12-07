using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain;
using Happymeal.Domain.Events;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Happymeal.UnitTests.Infrastructure.Repositories;

/// <summary>The context has no server behind it: a save that was not rejected would fail trying to connect.</summary>
public class UnitOfWorkDomainEventsTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public enum SavePath
    {
        ContextSaveChanges,
        ContextSaveChangesAsync,
        UnitOfWorkSave,
        UnitOfWorkTrySave
    }

    [Theory]
    [InlineData(SavePath.ContextSaveChanges)]
    [InlineData(SavePath.ContextSaveChangesAsync)]
    [InlineData(SavePath.UnitOfWorkSave)]
    [InlineData(SavePath.UnitOfWorkTrySave)]
    public async Task SaveEntitiesAsync_WhenAHandlerSaves_ShouldThrow(SavePath path)
    {
        // Arrange
        await using var dbContext = CreateContext();
        IUnitOfWork unitOfWork = null!;
        unitOfWork = CreateUnitOfWork(dbContext, async () =>
        {
            switch (path)
            {
                case SavePath.ContextSaveChanges:
                    dbContext.SaveChanges();
                    break;
                case SavePath.ContextSaveChangesAsync:
                    await dbContext.SaveChangesAsync(CancellationToken);
                    break;
                case SavePath.UnitOfWorkSave:
                    await unitOfWork.SaveEntitiesAsync(CancellationToken);
                    break;
                default:
                    await unitOfWork.TrySaveEntitiesAsync(CancellationToken);
                    break;
            }

            return Result.Success();
        });
        dbContext.Recipes.Add(CreateRecipe());

        // Act
        var save = async () => await unitOfWork.TrySaveEntitiesAsync(CancellationToken);

        // Assert
        await save.Should().ThrowAsync<InvalidOperationException>().WithMessage("Domain event handlers must not save*");
        dbContext.IsDispatchingDomainEvents.Should().BeFalse();
        dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task SaveEntitiesAsync_WhenAHandlerFails_ShouldReturnItsErrorWithoutSaving()
    {
        // Arrange
        await using var dbContext = CreateContext();
        var unitOfWork = CreateUnitOfWork(
            dbContext,
            () => Task.FromResult(Result.Failure(Error.Conflict("Not allowed.", "tests.notAllowed"))));
        dbContext.Recipes.Add(CreateRecipe());

        // Act
        var result = await unitOfWork.SaveEntitiesAsync(CancellationToken);

        // Assert
        result.Error!.Code.Should().Be("tests.notAllowed");
        dbContext.ChangeTracker.Entries().Should().BeEmpty();
    }

    private static HappymealDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<HappymealDbContext>()
            .UseNpgsql("Host=unused;Database=unused;Username=unused")
            .Options;

        return new HappymealDbContext(options);
    }

    private static Recipe CreateRecipe()
    {
        return Recipe.Create(Guid.CreateVersion7(), Household.DefaultId, new RecipeParams("Soup")).Value;
    }

    private static UnitOfWork CreateUnitOfWork(
        HappymealDbContext dbContext,
        Func<Task<Result>> handle)
    {
        var services = new ServiceCollection()
            .AddSingleton<IDomainEventHandler<RecipeCreatedDomainEvent>>(new DelegateHandler(handle))
            .BuildServiceProvider();

        return new UnitOfWork(
            dbContext,
            new DomainEventDispatcher(services),
            Substitute.For<IRecipeRepository>(),
            Substitute.For<IRefreshTokenRepository>());
    }

    private sealed class DelegateHandler(Func<Task<Result>> handle) : IDomainEventHandler<RecipeCreatedDomainEvent>
    {
        public Task<Result> HandleAsync(
            RecipeCreatedDomainEvent domainEvent,
            Guid correlationId,
            CancellationToken cancellationToken = default)
        {
            return handle();
        }
    }
}
