using Happymeal.MenuPlanning.API.Configuration;
using Happymeal.MenuPlanning.Application.Configuration;
using Happymeal.MenuPlanning.Infrastructure.Configuration;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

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
