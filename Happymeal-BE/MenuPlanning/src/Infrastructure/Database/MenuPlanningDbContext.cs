using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Database;

public class MenuPlanningDbContext : DbContext
{
    public const string Schema = "MenuPlanning";

    public MenuPlanningDbContext(DbContextOptions<MenuPlanningDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MenuPlanningDbContext).Assembly);
    }
}
