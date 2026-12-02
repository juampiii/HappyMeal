using Happymeal.Domain;
using Happymeal.Domain.Params;
using Happymeal.Infrastructure.Database;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;

namespace Happymeal.IntegrationTests.Infrastructure;

/// <summary>Base class for integration tests. Resets the database before each test.</summary>
[Collection(HappymealCollection.Name)]
public abstract class TestBase(HappymealApiFactory factory) : IAsyncLifetime
{
    protected HappymealApiFactory Factory { get; } = factory;
    protected HttpClient Client { get; } = factory.CreateClient();

    /// <summary>The email of the household member that <see cref="Client"/> signs in as by default.</summary>
    protected const string DefaultMemberEmail = "member@example.com";

    /// <summary>The id of the seeded member that <see cref="Client"/> signs in as; it is the token's <c>sub</c> claim.</summary>
    protected Guid DefaultMemberId { get; } = Guid.CreateVersion7();

    /// <summary>
    /// When true, a member is seeded after each reset and <see cref="Client"/> sends its access token.
    /// Tests of the anonymous endpoints turn it off.
    /// </summary>
    protected virtual bool AuthenticateAsMember => true;

    public virtual async ValueTask InitializeAsync()
    {
        await Factory.ResetDatabaseAsync();
        if (AuthenticateAsMember)
        {
            await SeedAsync(db => db.HouseholdMembers
                .AddAsync(HouseholdMember.Create(DefaultMemberId, Domain.Household.DefaultId, new HouseholdMemberParams(DefaultMemberEmail)).Value)
                .AsTask());
            Authenticate(Client, DefaultMemberEmail);
        }
    }

    /// <summary>Makes <paramref name="client"/> send a valid access token for <paramref name="email"/>.</summary>
    protected void Authenticate(HttpClient client, string email = DefaultMemberEmail)
    {
        var memberId = email == DefaultMemberEmail ? DefaultMemberId : (Guid?)null;
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", Factory.CreateAccessToken(email, memberId));
    }

    public virtual ValueTask DisposeAsync()
    {
        Client.Dispose();
        return ValueTask.CompletedTask;
    }

    protected async Task SeedAsync(Func<HappymealDbContext, Task> seed)
    {
        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<HappymealDbContext>();
        await seed(dbContext);
        await dbContext.SaveChangesAsync();
    }

    protected async Task<T> QueryAsync<T>(Func<HappymealDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<HappymealDbContext>();
        return await query(dbContext);
    }
}
