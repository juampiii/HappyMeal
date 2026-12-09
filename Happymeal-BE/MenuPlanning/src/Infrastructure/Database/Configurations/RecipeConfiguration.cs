using Happymeal.MenuPlanning.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Happymeal.MenuPlanning.Infrastructure.Database.Configurations;

internal sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("Recipes");

        builder.HasKey(recipe => recipe.Id);
        builder.Property(recipe => recipe.Id).ValueGeneratedNever();

        builder.Property(recipe => recipe.Name)
            .HasMaxLength(Recipe.NameMaxLength)
            .IsRequired();

        builder.Property(recipe => recipe.Revision).IsRowVersion();

        // The list of a household, available recipes only.
        builder.HasIndex(recipe => new { recipe.HouseholdId, recipe.Name });
    }
}
