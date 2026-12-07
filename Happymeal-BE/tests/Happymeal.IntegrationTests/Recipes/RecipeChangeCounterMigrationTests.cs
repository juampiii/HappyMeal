using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Recipes;

public class RecipeChangeCounterMigrationTests
{
    private const string MigrationBeforeChangeCounter = "20261203153448_AddIngredientRemark";

    [Fact]
    public async Task MigrateAsync_WhenRecipesExist_ShouldKeepThemAndStartTheirChangeCounterAtOne()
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
        await migrator.MigrateAsync(MigrationBeforeChangeCounter, cancellationToken);

        var draftId = Guid.CreateVersion7();
        var hiddenId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Happymeal"."Recipes"
                ("Id", "HouseholdId", "Name", "IsHidden", "IsPublished", "Version", "CreatedOn", "CreatedBy")
            VALUES
                ({draftId}, {Domain.Household.DefaultId}, 'Soup', FALSE, FALSE, 1, {DateTimeOffset.UnixEpoch}, 'legacy'),
                ({hiddenId}, {Domain.Household.DefaultId}, 'Stew', TRUE, TRUE, 1, {DateTimeOffset.UnixEpoch}, 'legacy')
            """, cancellationToken);

        // Act
        await migrator.MigrateAsync(cancellationToken: cancellationToken);

        // Assert
        var recipes = await db.Recipes.AsNoTracking().OrderBy(recipe => recipe.Name).ToListAsync(cancellationToken);
        recipes.Select(recipe => recipe.Id).Should().Equal(draftId, hiddenId);
        recipes.Select(recipe => recipe.Name).Should().Equal("Soup", "Stew");
        recipes.Should().OnlyContain(recipe => recipe.ChangeCounter == 1);
        db.Database.HasPendingModelChanges().Should().BeFalse();
    }
}
