using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Happymeal.API.Dtos;
using Happymeal.Contracts;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Configuration;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.IntegrationEvents;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Happymeal.IntegrationTests.Messaging;

public sealed class RecipeResendSnapshotTests(HappymealApiFactory factory) : TestBase(factory)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ResendAllAsync_WhenARecipeChangesWhileItIsRead_ShouldQueueASingleVersionOfIt()
    {
        // Arrange
        var recipeId = Guid.CreateVersion7();
        var createResponse = await Client.PostAsJsonAsync(
            "api/recipes",
            new CreateRecipeRequestDto(
                recipeId,
                "Burger",
                Ingredients: [new IngredientParams("Beef", 150m, "g")],
                Steps: ["Cook"]),
            CancellationToken);
        var publishResponse = await Client.PostAsync($"api/recipes/{recipeId}/publish", null, CancellationToken);
        var created = await QueryAsync(db => db.OutboxMessages.SingleAsync(CancellationToken));
        var change = new ChangeBeforeSecondQuery(Factory.Services.GetRequiredService<IConfiguration>()
            .GetConnectionString(ServiceExtensions.ConnectionStringName)!);
        await using var services = ServiceHarness.CreateServices(
            Factory,
            collection => collection.ConfigureDbContext<HappymealDbContext>(options => options.AddInterceptors(change)));
        await using var scope = services.CreateAsyncScope();
        var resender = scope.ServiceProvider.GetRequiredService<RecipeResender>();

        // Act
        await resender.ResendAllAsync(CancellationToken);

        // Assert
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        change.WasApplied.Should().BeTrue();
        var resent = await QueryAsync(db => db.OutboxMessages
            .SingleAsync(message => message.Id != created.Id, CancellationToken));
        resent.Type.Should().Be("recipe.published");
        var body = JsonSerializer.Deserialize<RecipePublishedIntegrationEvent>(
            resent.Payload,
            JsonSerializerOptions.Web)!;
        body.Version.Should().Be(2);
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
                    UPDATE "Happymeal"."Recipes" SET "Name" = 'Veggie', "ChangeCounter" = 3;
                    UPDATE "Happymeal"."RecipeIngredients" SET "Name" = 'Tofu';
                    """,
                    connection);
                await change.ExecuteNonQueryAsync(cancellationToken);
                WasApplied = true;
            }

            return result;
        }
    }
}
