using Happymeal.Infrastructure.Database;
using Happymeal.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Recipes;

public class OutboxTraceParentMigrationTests
{
    private const string MigrationBeforeTraceParent = "20261207155144_StoreIntegrationEventsInOutbox";

    [Fact]
    public async Task MigrateAsync_WhenTheOutboxHasRows_ShouldAddAnOptionalColumnAndLeaveTheRowsAsTheyWere()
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
        await migrator.MigrateAsync(MigrationBeforeTraceParent, cancellationToken);

        var pendingId = Guid.CreateVersion7();
        var processedId = Guid.CreateVersion7();
        var occurredOn = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Happymeal"."OutboxMessages"
                ("Id", "Type", "SchemaVersion", "Payload", "OccurredOn", "ProcessedOn", "ClaimedAt", "Attempts", "Error", "CorrelationId")
            VALUES
                ({pendingId}, 'recipe.published', 1, 'pending', {occurredOn}, NULL, NULL, 0, NULL, {Guid.NewGuid()}),
                ({processedId}, 'recipe.hidden', 1, 'processed', {occurredOn}, {occurredOn}, {occurredOn}, 1, 'old error', {Guid.NewGuid()})
            """, cancellationToken);

        // Act
        await migrator.MigrateAsync(cancellationToken: cancellationToken);

        // Assert
        var rows = await db.OutboxMessages.AsNoTracking().ToDictionaryAsync(m => m.Id, cancellationToken);
        rows.Should().HaveCount(2);
        rows.Values.Should().OnlyContain(m => m.TraceParent == null);
        rows[pendingId].ProcessedOn.Should().BeNull();
        rows[pendingId].Payload.Should().Be("pending");
        rows[processedId].ProcessedOn.Should().Be(occurredOn);
        rows[processedId].Attempts.Should().Be(1);
        rows[processedId].Error.Should().Be("old error");
        db.Database.HasPendingModelChanges().Should().BeFalse();

        var traceParent = $"00-{new string('a', 32)}-{new string('b', 16)}-01";
        await db.OutboxMessages.Where(m => m.Id == pendingId).ExecuteUpdateAsync(
            rows => rows.SetProperty(m => m.TraceParent, traceParent),
            cancellationToken);
        (await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == pendingId, cancellationToken))
            .TraceParent.Should().Be(traceParent);
    }
}
