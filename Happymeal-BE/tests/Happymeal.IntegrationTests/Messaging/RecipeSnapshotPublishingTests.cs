using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Happymeal.API.Configuration;
using Happymeal.API.Dtos;
using Happymeal.Common.DomainEvents;
using Happymeal.Common.IntegrationEvents;
using Happymeal.Contracts;
using Happymeal.Domain.Events;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Configuration;
using Happymeal.Infrastructure.Database;
using Happymeal.IntegrationTests.Infrastructure;
using Happymeal.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class RecipeSnapshotPublishingTests(HappymealApiFactory factory) : TestBase(factory)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Publishing_WhenTheRecipeChangesWhileItIsRead_ShouldSendASingleVersionOfIt()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var createResponse = await Client.PostAsJsonAsync(
            "api/recipes",
            new CreateRecipeRequestDto(recipeId, "Burger", Ingredients: [new IngredientParams("Beef", 150m, "g")]),
            CancellationToken);
        var configuration = Factory.Services.GetRequiredService<IConfiguration>();
        var change = new ChangeBeforeSecondQuery(
            configuration.GetConnectionString(ServiceExtensions.ConnectionStringName)!);
        var publisher = new RecordingPublisher();

        // A container of its own, without background workers, so only this test publishes through it.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiServices();
        services.AddInfrastructure(configuration);
        services.ConfigureDbContext<HappymealDbContext>(options => options.AddInterceptors(change));
        services.AddSingleton<IMessagePublisher>(publisher);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>();

        // Act
        var result = await dispatcher.DispatchAsync(
            new RecipeUpdatedDomainEvent(recipeId, "Burger"),
            Guid.NewGuid(),
            CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        result.IsSuccess.Should().BeTrue();
        change.WasApplied.Should().BeTrue();
        var body = publisher.Bodies.Should().ContainSingle().Which.Should().BeOfType<RecipeChangedIntegrationEvent>().Subject;
        body.Version.Should().Be(1);
        body.Name.Should().Be("Burger");
        body.Ingredients.Should().ContainSingle().Which.Name.Should().Be("Beef");
    }

    /// <summary>Commits a change of the recipe between the first and the second query that read it.</summary>
    private sealed class ChangeBeforeSecondQuery(string connectionString) : DbCommandInterceptor
    {
        private int _queries;

        public bool WasApplied { get; private set; }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (++_queries == 2)
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var change = new NpgsqlCommand(
                    """
                    UPDATE "Happymeal"."Recipes" SET "Name" = 'Veggie', "ChangeCounter" = 2;
                    UPDATE "Happymeal"."RecipeIngredients" SET "Name" = 'Tofu';
                    """,
                    connection);
                await change.ExecuteNonQueryAsync(cancellationToken);
                WasApplied = true;
            }

            return result;
        }
    }

    private sealed class RecordingPublisher : IMessagePublisher
    {
        public ConcurrentQueue<object> Bodies { get; } = new();

        public Task<PublishResult> PublishAsync<TEvent>(
            OutgoingMessage<TEvent> message,
            CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            Bodies.Enqueue(message.Body);
            return Task.FromResult(new PublishResult(PublishStatus.Published));
        }
    }
}
