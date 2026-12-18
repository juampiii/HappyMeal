using Happymeal.API.Configuration;
using Happymeal.Application.Configuration;
using Happymeal.Common.Health;
using Happymeal.Infrastructure.Configuration;
using Happymeal.Infrastructure.Database;
using Happymeal.Infrastructure.Household;
using Happymeal.Infrastructure.IntegrationEvents;
using Happymeal.Observability;
using Microsoft.EntityFrameworkCore;

// The image's health check: asks the running service for /health and exits, without building the host.
if (HealthProbe.IsRequested(args))
{
    Environment.ExitCode = await HealthProbe.RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);

// The name is the default; OTEL_SERVICE_NAME overrides it.
builder.AddHappymealObservability("happymeal-recipebook");

builder.Services.AddApiServices();
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// A one-off command: the host is never started, so neither are the web server and the background workers.
if (args is ["resend-recipes", ..])
{
    await using (app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var resender = scope.ServiceProvider.GetRequiredService<RecipeResender>();
        await resender.ResendAllAsync();
    }

    return;
}

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<HappymealDbContext>();
    await context.Database.MigrateAsync();
}

await using (var scope = app.Services.CreateAsyncScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<HouseholdMemberSeeder>();
    await seeder.SeedAsync();
}

app.UseApiServices();

app.Run();
