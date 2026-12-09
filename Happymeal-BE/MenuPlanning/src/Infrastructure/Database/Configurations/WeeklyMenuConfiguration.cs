using Happymeal.MenuPlanning.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Happymeal.MenuPlanning.Infrastructure.Database.Configurations;

// No xmin token: the last change saved wins, and a concurrent edit of the same week must not fail a write.
internal sealed class WeeklyMenuConfiguration : IEntityTypeConfiguration<WeeklyMenu>
{
    public void Configure(EntityTypeBuilder<WeeklyMenu> builder)
    {
        builder.ToTable("WeeklyMenus");

        builder.HasKey(menu => menu.Id);
        builder.Property(menu => menu.Id).ValueGeneratedNever();

        builder.HasMany(menu => menu.Meals)
            .WithOne()
            .HasForeignKey(meal => meal.WeeklyMenuId)
            .OnDelete(DeleteBehavior.Cascade);

        // One row per household and week.
        builder.HasIndex(menu => new { menu.HouseholdId, menu.WeekStart }).IsUnique();
    }
}

internal sealed class MealConfiguration : IEntityTypeConfiguration<Meal>
{
    public void Configure(EntityTypeBuilder<Meal> builder)
    {
        builder.ToTable("Meals");

        builder.HasKey(meal => meal.Id);
        builder.Property(meal => meal.Id).ValueGeneratedNever();

        builder.Property(meal => meal.MealType).HasConversion<string>().HasMaxLength(16);

        builder.HasMany(meal => meal.PlannedRecipes)
            .WithOne()
            .HasForeignKey(planned => planned.MealId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(meal => new { meal.WeeklyMenuId, meal.Day, meal.MealType }).IsUnique();
    }
}

internal sealed class PlannedRecipeConfiguration : IEntityTypeConfiguration<PlannedRecipe>
{
    public void Configure(EntityTypeBuilder<PlannedRecipe> builder)
    {
        builder.ToTable("PlannedRecipes");

        builder.HasKey(planned => planned.Id);
        builder.Property(planned => planned.Id).ValueGeneratedNever();

        // The recipe is a plain id, with no foreign key: a hidden recipe, or one that arrives late, must not block the plan.
        builder.Property(planned => planned.RecipeId).IsRequired();

        // A recipe is unique within a meal. It also serves the lookups of a meal.
        builder.HasIndex(planned => new { planned.MealId, planned.RecipeId }).IsUnique();
    }
}
