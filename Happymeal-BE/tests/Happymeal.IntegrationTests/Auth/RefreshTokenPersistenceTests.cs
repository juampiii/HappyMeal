using Happymeal.Domain;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.IntegrationTests.Auth;

public class RefreshTokenPersistenceTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private static RefreshToken CreateToken(string hash)
    {
        return RefreshToken.Issue(Guid.CreateVersion7(), Guid.CreateVersion7(), hash, "Ana", DateTimeOffset.UtcNow.AddDays(90));
    }

    [Fact]
    public async Task SaveChangesAsync_WhenTokenIsAdded_ShouldPersistFieldsAndAudit()
    {
        // Arrange
        var token = CreateToken("hash-1");

        // Act
        await SeedAsync(db => db.RefreshTokens.AddAsync(token, CancellationToken).AsTask());

        // Assert
        var stored = await QueryAsync(db => db.RefreshTokens.SingleAsync(CancellationToken));
        stored.TokenHash.Should().Be("hash-1");
        stored.MemberId.Should().Be(token.MemberId);
        stored.DisplayName.Should().Be("Ana");
        stored.UsedOn.Should().BeNull();
        stored.RevokedOn.Should().BeNull();
        stored.CreatedBy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SaveChangesAsync_WhenHashIsRepeated_ShouldRejectDuplicate()
    {
        // Arrange
        await SeedAsync(db => db.RefreshTokens.AddAsync(CreateToken("same-hash"), CancellationToken).AsTask());

        // Act
        var save = () => SeedAsync(db => db.RefreshTokens.AddAsync(CreateToken("same-hash"), CancellationToken).AsTask());

        // Assert
        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task SaveChangesAsync_WhenTokenWasChangedConcurrently_ShouldThrowConcurrencyException()
    {
        // Arrange
        await SeedAsync(db => db.RefreshTokens.AddAsync(CreateToken("hash-2"), CancellationToken).AsTask());

        // Act
        var save = () => SeedAsync(async db =>
        {
            var first = await db.RefreshTokens.AsTracking().SingleAsync(CancellationToken);
            await using var otherDb = new Happymeal.Infrastructure.Database.HappymealDbContext(
                new DbContextOptionsBuilder<Happymeal.Infrastructure.Database.HappymealDbContext>()
                    .UseNpgsql(db.Database.GetConnectionString())
                    .Options);
            var second = await otherDb.RefreshTokens.AsTracking().SingleAsync(CancellationToken);
            second.MarkUsed(DateTimeOffset.UtcNow);
            await otherDb.SaveChangesAsync(CancellationToken);
            first.MarkUsed(DateTimeOffset.UtcNow);
        });

        // Assert
        await save.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }
}
