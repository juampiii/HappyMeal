using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Dtos;
using Happymeal.Common.DomainEvents;
using Happymeal.Common.Results;
using Happymeal.Domain.Events;
using Happymeal.Infrastructure.Database;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Happymeal.IntegrationTests.Recipes;

public class RecipeCorrelationTests(HappymealApiFactory factory) : TestBase(factory)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Request_WhenItQueuesSeveralEvents_ShouldGiveThemAndItsLogsOneCorrelationIdOfItsOwn()
    {
        // Arrange: publishing and then hiding each new recipe makes its creation queue two events.
        using var logs = new CapturedLogs();
        await using var api = Factory.WithWebHostBuilder(builder => builder
            .ConfigureLogging(logging => logging.AddProvider(logs))
            .ConfigureServices(services => services
                .AddScoped<IDomainEventHandler<RecipeCreatedDomainEvent>, PublishCreatedRecipeHandler>()
                .AddScoped<IDomainEventHandler<RecipePublishedDomainEvent>, HidePublishedRecipeHandler>()));
        using var client = api.CreateClient();
        Authenticate(client);
        var firstId = Guid.CreateVersion7();
        var secondId = Guid.CreateVersion7();

        // Act
        var firstResponse = await client.PostAsJsonAsync(
            "api/recipes",
            new CreateRecipeRequestDto(firstId, "Burger", Ingredients: [new("Beef")], Steps: ["Cook"]),
            CancellationToken);
        var secondResponse = await client.PostAsJsonAsync(
            "api/recipes",
            new CreateRecipeRequestDto(secondId, "Salad", Ingredients: [new("Lettuce")], Steps: ["Wash"]),
            CancellationToken);

        // Assert
        firstResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        secondResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var messages = await QueryAsync(db => db.OutboxMessages.ToListAsync(CancellationToken));
        var first = messages.Where(m => m.Payload.Contains(firstId.ToString())).ToList();
        var second = messages.Where(m => m.Payload.Contains(secondId.ToString())).ToList();
        first.Should().HaveCount(2);
        second.Should().HaveCount(2);
        var firstCorrelationId = first.Select(m => m.CorrelationId).Distinct().Should().ContainSingle().Subject;
        var secondCorrelationId = second.Select(m => m.CorrelationId).Distinct().Should().ContainSingle().Subject;
        firstCorrelationId.Should().NotBeEmpty().And.NotBe(secondCorrelationId);
        logs.Contains($"Recipe {firstId} created", firstCorrelationId).Should().BeTrue();
        logs.Contains($"Recipe {secondId} created", secondCorrelationId).Should().BeTrue();
    }

    private sealed class PublishCreatedRecipeHandler(HappymealDbContext dbContext)
        : IDomainEventHandler<RecipeCreatedDomainEvent>
    {
        public Task<Result> HandleAsync(
            RecipeCreatedDomainEvent domainEvent,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(dbContext.Recipes.Local.FindEntry(domainEvent.RecipeId)!.Entity.Publish());
        }
    }

    private sealed class HidePublishedRecipeHandler(HappymealDbContext dbContext)
        : IDomainEventHandler<RecipePublishedDomainEvent>
    {
        public Task<Result> HandleAsync(
            RecipePublishedDomainEvent domainEvent,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(dbContext.Recipes.Local.FindEntry(domainEvent.RecipeId)!.Entity.Hide());
        }
    }
}
