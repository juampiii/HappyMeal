using Happymeal.MenuPlanning.Domain;
using Happymeal.Messaging.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.Infrastructure.Database;

public class MenuPlanningDbContext : DbContext
{
    public const string Schema = "MenuPlanning";

    public DbSet<Recipe> Recipes { get; set; } = null!;

    public DbSet<WeeklyMenu> WeeklyMenus { get; set; } = null!;

    public MenuPlanningDbContext(DbContextOptions<MenuPlanningDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MenuPlanningDbContext).Assembly);
        modelBuilder.AddInbox();
    }
}
