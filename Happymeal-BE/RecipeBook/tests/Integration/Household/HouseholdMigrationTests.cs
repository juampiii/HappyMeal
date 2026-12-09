using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Household;

public class HouseholdMigrationTests
{
    private const string MigrationBeforeHousehold = "20261129103554_AddRefreshTokens";

    [Fact]
    public async Task MigrateAsync_WhenMembersAndRecipesExist_ShouldAssignAllOfThemToTheHousehold()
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
        await migrator.MigrateAsync(MigrationBeforeHousehold, cancellationToken);

        Guid[] memberIds = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        foreach (var memberId in memberIds)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Happymeal"."HouseholdMembers" ("Id", "Email", "CreatedOn", "CreatedBy")
                VALUES ({memberId}, {$"{memberId}@example.com"}, {DateTimeOffset.UnixEpoch}, 'legacy')
                """, cancellationToken);
        }

        Guid[] recipeIds = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        string[] recipeNames = ["Soup", "Hidden stew"];
        bool[] hidden = [false, true];
        for (var i = 0; i < recipeIds.Length; i++)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Happymeal"."Recipes"
                    ("Id", "Name", "IsHidden", "IsPublished", "Version", "CreatedOn", "CreatedBy")
                VALUES ({recipeIds[i]}, {recipeNames[i]}, {hidden[i]}, FALSE, 1, {DateTimeOffset.UnixEpoch}, 'legacy')
                """, cancellationToken);
        }

        // Act
        await migrator.MigrateAsync(cancellationToken: cancellationToken);

        // Assert
        var household = await db.Households.AsNoTracking().SingleAsync(cancellationToken);
        household.Id.Should().Be(Domain.Household.DefaultId);
        household.Name.Should().Be("Home");

        var members = await db.HouseholdMembers.AsNoTracking().ToListAsync(cancellationToken);
        members.Select(member => member.Id).Should().BeEquivalentTo(memberIds);
        members.Should().OnlyContain(member => member.HouseholdId == household.Id);

        var recipes = await db.Recipes.AsNoTracking().ToListAsync(cancellationToken);
        recipes.Select(recipe => recipe.Id).Should().BeEquivalentTo(recipeIds);
        recipes.Should().OnlyContain(recipe => recipe.HouseholdId == household.Id);
        db.Database.HasPendingModelChanges().Should().BeFalse();

        // The downgrade keeps the data, and the migration can be applied again.
        await migrator.MigrateAsync(MigrationBeforeHousehold, cancellationToken);
        await migrator.MigrateAsync(cancellationToken: cancellationToken);
        var reapplied = await db.Recipes.AsNoTracking().ToListAsync(cancellationToken);
        reapplied.Select(recipe => recipe.Id).Should().BeEquivalentTo(recipeIds);
        reapplied.Should().OnlyContain(recipe => recipe.HouseholdId == Domain.Household.DefaultId);
    }
}
