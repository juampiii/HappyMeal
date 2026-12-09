using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Happymeal.MenuPlanning.Infrastructure.Database;

/// <summary>Used only by the dotnet-ef CLI. The connection string is never opened when adding a migration.</summary>
internal sealed class DesignTimeMenuPlanningDbContext : IDesignTimeDbContextFactory<MenuPlanningDbContext>
{
    public MenuPlanningDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=menuplanning")
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking)
            .Options;

        return new MenuPlanningDbContext(options);
    }
}
