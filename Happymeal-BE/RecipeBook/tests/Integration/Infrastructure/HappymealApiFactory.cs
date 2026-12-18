using Happymeal.Application.Common.Interfaces;
using Happymeal.Infrastructure.Configuration;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Recognition;
using Happymeal.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Respawn;
using System.Data.Common;
using System.Security.Cryptography;
using Testcontainers.PostgreSql;

namespace Happymeal.IntegrationTests.Infrastructure;

/// <summary>Boots the API against a real PostgreSQL container. One instance is shared by the whole test collection.</summary>
public sealed class HappymealApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Generated for each test run, in the format of the setting. No private key is committed.</summary>
    public static readonly string JwtPrivateKey = GeneratePrivateKey();

    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("happymeal")
        .Build();

    public FakeRecognizerNetwork Recognizer { get; } = new();

    /// <summary>
    /// The spans and the logs of the API, as the shared observability setup sends them. Only the host of this
    /// factory feeds it (see <see cref="ConfigureWebHost"/>).
    /// </summary>
    public TelemetryCapture Telemetry { get; } = new();

    /// <summary>Extra settings of the API. Set them before the factory is initialized.</summary>
    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    private int _telemetryAttached;
    private Respawner _respawner = null!;
    private DbConnection _respawnConnection = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgresContainer.StartAsync();

        using (var scope = Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<HappymealDbContext>();
            await dbContext.Database.MigrateAsync();
        }

        _respawnConnection = new NpgsqlConnection(_postgresContainer.GetConnectionString());
        await _respawnConnection.OpenAsync();
        _respawner = await Respawner.CreateAsync(_respawnConnection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = [HappymealDbContext.Schema],
            // The migration inserts the single household, so its table is cleaned by hand.
            TablesToIgnore = ["__EFMigrationsHistory", "Households"]
        });
    }

    /// <summary>Mints an access token the API accepts, the same way a real sign-in does.</summary>
    public string CreateAccessToken(string email, Guid? memberId = null)
    {
        var issuer = Services.GetRequiredService<IAccessTokenIssuer>();
        return issuer.Issue(memberId ?? Guid.CreateVersion7(), email, Domain.Household.DefaultId, 1).Value;
    }

    public async Task ResetDatabaseAsync()
    {
        await _respawner.ResetAsync(_respawnConnection);

        // Keeps the household inserted by the migration and removes the ones added by a test.
        await using var command = _respawnConnection.CreateCommand();
        command.CommandText = $"""
            DELETE FROM "{HappymealDbContext.Schema}"."Households" WHERE "Id" <> '{Domain.Household.DefaultId}'
            """;
        await command.ExecuteNonQueryAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await _respawnConnection.DisposeAsync();
        await _postgresContainer.DisposeAsync();
        await base.DisposeAsync();
    }

    private static string GeneratePrivateKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Convert.ToBase64String(key.ExportPkcs8PrivateKey());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting(
            $"ConnectionStrings:{ServiceExtensions.ConnectionStringName}",
            _postgresContainer.GetConnectionString());
        builder.UseSetting("Authentication:Jwt:PrivateKey", JwtPrivateKey);
        builder.UseSetting("Authentication:Jwt:Issuer", "happymeal-tests");
        builder.UseSetting("Authentication:Jwt:Audience", "happymeal-tests");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            // ConfigureWebHost also runs for every host that WithWebHostBuilder derives. The ActivitySource of
            // ASP.NET Core is process-wide, so each live host with the same capture would export the same server
            // span into it. The first host built is the one of the factory; derived hosts keep the setup of the
            // service but no capture.
            if (Interlocked.Exchange(ref _telemetryAttached, 1) == 0)
            {
                Telemetry.AttachTo(services);
            }

            services.RemoveAll<IGoogleTokenVerifier>();
            services.AddSingleton<IGoogleTokenVerifier, FakeGoogleTokenVerifier>();
            services.AddHttpClient(RecognizerServiceExtensions.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => Recognizer);
        });
    }
}
