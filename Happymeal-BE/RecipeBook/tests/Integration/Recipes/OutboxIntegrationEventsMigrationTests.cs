using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Recipes;

public class OutboxIntegrationEventsMigrationTests
{
    private const string MigrationBeforeIntegrationEvents = "20261207125447_AddRecipeChangeCounter";

    [Fact]
    public async Task MigrateAsync_WhenTheOutboxHoldsDomainEvents_ShouldCloseThePendingOnesAndKeepTheRest()
    {
        // Arrange: use an isolated database because this test changes its schema.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(cancellationToken);
        var options = new DbContextOptionsBuilder<HappymealDbContext>()
            .UseNpgsql(postgres.GetConnectionString())
            .Options;
        await using var db = new HappymealDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(MigrationBeforeIntegrationEvents, cancellationToken);

        var pendingId = Guid.CreateVersion7();
        var waitingId = Guid.CreateVersion7();
        var processedId = Guid.CreateVersion7();
        var processedOn = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Happymeal"."OutboxMessages"
                ("Id", "Type", "Payload", "OccurredOn", "ProcessedOn", "ClaimedAt", "Attempts", "Error", "CorrelationId")
            VALUES
                ({pendingId}, 'Happymeal.Domain.Events.RecipeCreatedDomainEvent', 'pending', {processedOn},
                    NULL, NULL, 0, NULL, {Guid.NewGuid()}),
                ({waitingId}, 'Happymeal.Domain.Events.RecipeUpdatedDomainEvent', 'waiting', {processedOn},
                    NULL, {processedOn}, 0, 'Messaging is not configured.', {Guid.NewGuid()}),
                ({processedId}, 'Happymeal.Domain.Events.RecipeHiddenDomainEvent', 'processed', {processedOn},
                    {processedOn}, {processedOn}, 0, NULL, {Guid.NewGuid()})
            """, cancellationToken);

        // Act
        await migrator.MigrateAsync(cancellationToken: cancellationToken);

        // Assert
        var rows = await db.OutboxMessages.AsNoTracking().ToDictionaryAsync(m => m.Id, cancellationToken);
        rows.Should().HaveCount(3);
        rows.Values.Should().OnlyContain(m => m.SchemaVersion == 0 && m.ProcessedOn != null);

        rows[pendingId].DeadLetteredOn.Should().NotBeNull();
        rows[pendingId].Error.Should().StartWith("Closed by migration");
        rows[waitingId].DeadLetteredOn.Should().NotBeNull();
        rows[waitingId].Error.Should().StartWith("Closed by migration");

        rows[processedId].ProcessedOn.Should().Be(processedOn);
        rows[processedId].DeadLetteredOn.Should().BeNull();
        rows[processedId].Error.Should().BeNull();
        rows[processedId].Payload.Should().Be("processed");
        db.Database.HasPendingModelChanges().Should().BeFalse();
    }
}
