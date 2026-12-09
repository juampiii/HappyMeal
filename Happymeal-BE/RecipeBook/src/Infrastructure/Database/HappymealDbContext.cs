using Happymeal.Domain;
using Happymeal.Domain.Base;
using Happymeal.Messaging.Outbox;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.Infrastructure.Database;

public class HappymealDbContext : DbContext
{
    public const string Schema = "Happymeal";
    public const string RecipeNameCollation = "happymeal_recipe_name";

    public DbSet<Recipe> Recipes { get; set; } = null!;
    public DbSet<Domain.Household> Households { get; set; } = null!;
    public DbSet<HouseholdMember> HouseholdMembers { get; set; } = null!;
    public DbSet<RefreshToken> RefreshTokens { get; set; } = null!;
    public DbSet<OutboxMessage> OutboxMessages { get; set; } = null!;

    public HappymealDbContext(DbContextOptions<HappymealDbContext> options) : base(options)
    {
    }

    /// <summary>Set while domain event handlers run. They share this context, and only their caller saves it.</summary>
    internal bool IsDispatchingDomainEvents { get; set; }

    // The other overloads of SaveChanges end in these two.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ThrowIfDispatchingDomainEvents();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDispatchingDomainEvents();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    internal void ThrowIfDispatchingDomainEvents()
    {
        if (IsDispatchingDomainEvents)
        {
            throw new InvalidOperationException(
                "Domain event handlers must not save: what they change is saved with the change that raised the event.");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasCollation(
            schema: "public",
            name: RecipeNameCollation,
            locale: "und-u-ks-level1",
            provider: "icu",
            deterministic: false);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HappymealDbContext).Assembly);
        modelBuilder.AddOutbox();
        ConfigureAuditFields(modelBuilder);
    }

    private static void ConfigureAuditFields(ModelBuilder modelBuilder)
    {
        var auditableTypes = modelBuilder.Model.GetEntityTypes()
            .Where(t => typeof(IAuditable).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType);

        foreach (var auditableType in auditableTypes)
        {
            var builder = modelBuilder.Entity(auditableType);
            builder.Property(nameof(IAuditable.CreatedBy)).HasMaxLength(IAuditable.UserMaxLength).IsRequired();
            builder.Property(nameof(IAuditable.ModifiedBy)).HasMaxLength(IAuditable.UserMaxLength);
        }
    }
}
