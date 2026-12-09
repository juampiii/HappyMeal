using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Recipes;

public class IngredientRemarkMigrationTests
{
    private const string MigrationBeforeRemark = "20261202105445_AddHousehold";

    [Fact]
    public async Task MigrateAsync_WhenRecipesWithIngredientsExist_ShouldLeaveThemUnchanged()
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
        await migrator.MigrateAsync(MigrationBeforeRemark, cancellationToken);

        var recipeId = Guid.CreateVersion7();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Happymeal"."Recipes"
                ("Id", "HouseholdId", "Name", "IsHidden", "IsPublished", "Version", "CreatedOn", "CreatedBy")
            VALUES ({recipeId}, {Domain.Household.DefaultId}, 'Soup', FALSE, FALSE, 1, {DateTimeOffset.UnixEpoch}, 'legacy')
            """, cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Happymeal"."RecipeIngredients" ("RecipeId", "Position", "Name", "Quantity", "Unit")
            VALUES ({recipeId}, 0, 'Water', 1.5, 'l'), ({recipeId}, 1, 'Salt', NULL, NULL)
            """, cancellationToken);

        // Act
        await migrator.MigrateAsync(cancellationToken: cancellationToken);

        // Assert
        var recipe = await db.Recipes.AsNoTracking().SingleAsync(cancellationToken);
        recipe.Id.Should().Be(recipeId);
        recipe.Name.Should().Be("Soup");
        var ingredients = recipe.Ingredients.OrderBy(ingredient => ingredient.Position).ToList();
        ingredients.Select(ingredient => ingredient.Name).Should().Equal("Water", "Salt");
        ingredients.Select(ingredient => ingredient.Quantity).Should().Equal(1.5m, null);
        ingredients.Select(ingredient => ingredient.Unit?.Code).Should().Equal("l", null);
        ingredients.Should().OnlyContain(ingredient => ingredient.Remark == null);
        db.Database.HasPendingModelChanges().Should().BeFalse();
    }
}
