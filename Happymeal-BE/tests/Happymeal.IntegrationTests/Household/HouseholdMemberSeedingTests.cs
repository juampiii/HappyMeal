using Happymeal.Application.Common.Interfaces;
using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Household;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Happymeal.IntegrationTests.Household;

public class HouseholdMemberSeedingTests(HappymealApiFactory factory) : TestBase(factory)
{
    protected override bool AuthenticateAsMember => false;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SeedAsync_WhenDatabaseIsEmpty_ShouldCreateConfiguredMembers()
    {
        // Act
        await SeedConfiguredMembersAsync("Ana@Example.com", "luis@example.com");

        // Assert
        var emails = await QueryAsync(db => db.HouseholdMembers
            .OrderBy(member => member.Email)
            .Select(member => member.Email)
            .ToListAsync(CancellationToken));
        emails.Should().Equal("ana@example.com", "luis@example.com");
        var householdIds = await QueryAsync(db => db.HouseholdMembers
            .Select(member => member.HouseholdId)
            .ToListAsync(CancellationToken));
        householdIds.Should().Equal(Domain.Household.DefaultId, Domain.Household.DefaultId);
    }

    [Fact]
    public async Task SeedAsync_WhenRunTwice_ShouldNotCreateDuplicates()
    {
        // Arrange
        await SeedConfiguredMembersAsync("ana@example.com", "luis@example.com");

        // Act
        await SeedConfiguredMembersAsync("ANA@example.com", "luis@example.com");

        // Assert
        var memberCount = await QueryAsync(db => db.HouseholdMembers.CountAsync(CancellationToken));
        memberCount.Should().Be(2);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenEmailExistsWithOtherCasing_ShouldRejectDuplicate()
    {
        // Arrange
        await SeedConfiguredMembersAsync("ana@example.com");
        var duplicate = HouseholdMember.Create(Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams("ANA@example.com")).Value;

        // Act
        var save = () => SeedAsync(db =>
        {
            db.HouseholdMembers.Add(duplicate);
            return Task.CompletedTask;
        });

        // Assert
        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Theory]
    [InlineData("ANA@example.com", true)]
    [InlineData("ana@example.com", true)]
    [InlineData("other@example.com", false)]
    public async Task ExistsByEmailAsync_ShouldIgnoreCase(string email, bool expected)
    {
        // Arrange
        await SeedConfiguredMembersAsync("ana@example.com");
        using var scope = Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IHouseholdMemberRepository>();

        // Act
        var exists = await repository.ExistsByEmailAsync(email, CancellationToken);

        // Assert
        exists.Should().Be(expected);
    }

    private async Task SeedConfiguredMembersAsync(params string[] emails)
    {
        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<HappymealDbContext>();
        var seeder = new HouseholdMemberSeeder(
            dbContext,
            Options.Create(new HouseholdOptions { Members = emails }),
            NullLogger<HouseholdMemberSeeder>.Instance);

        await seeder.SeedAsync(CancellationToken);
    }
}
