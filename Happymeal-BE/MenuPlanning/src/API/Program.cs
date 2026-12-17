using Happymeal.Common.Health;
using Happymeal.MenuPlanning.API.Configuration;
using Happymeal.MenuPlanning.Application.Configuration;
using Happymeal.MenuPlanning.Infrastructure.Configuration;
using Happymeal.MenuPlanning.Infrastructure.Database;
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
builder.AddHappymealObservability("happymeal-menuplanning");

builder.Services.AddApiServices();
builder.Services.AddApplicationServices();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<MenuPlanningDbContext>();
    await context.Database.MigrateAsync();
}

app.UseApiServices();

app.Run();
