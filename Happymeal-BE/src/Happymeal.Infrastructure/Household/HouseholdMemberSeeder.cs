using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Happymeal.Infrastructure.Household;

/// <summary>Creates the configured household members that are missing. Running it again creates no duplicates.</summary>
public sealed class HouseholdMemberSeeder(
    HappymealDbContext dbContext,
    IOptions<HouseholdOptions> options,
    ILogger<HouseholdMemberSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var configuredEmails = options.Value.Members
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(HouseholdMember.NormalizeEmail)
            .Distinct()
            .ToList();
        if (configuredEmails.Count == 0)
        {
            return;
        }

        var existingEmails = await dbContext.HouseholdMembers
            .Where(member => configuredEmails.Contains(member.Email))
            .Select(member => member.Email)
            .ToListAsync(cancellationToken);

        var createdCount = 0;
        foreach (var email in configuredEmails.Except(existingEmails))
        {
            var member = HouseholdMember.Create(
                Guid.CreateVersion7(), Domain.Household.DefaultId, new HouseholdMemberParams(email));
            if (member.IsFailure)
            {
                throw new InvalidOperationException(
                    $"Configured household member '{email}' is not valid: {member.Error!.Message}");
            }

            dbContext.HouseholdMembers.Add(member.Value);
            createdCount++;
        }

        if (createdCount == 0)
        {
            return;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded {Count} household member(s).", createdCount);
    }
}
