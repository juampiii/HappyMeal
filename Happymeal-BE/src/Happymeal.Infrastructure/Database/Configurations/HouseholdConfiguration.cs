using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Happymeal.Infrastructure.Database.Configurations;

internal sealed class HouseholdConfiguration : IEntityTypeConfiguration<Domain.Household>
{
    public void Configure(EntityTypeBuilder<Domain.Household> builder)
    {
        builder.ToTable("Households");

        builder.HasKey(household => household.Id);
        builder.Property(household => household.Id).ValueGeneratedNever();

        builder.Property(household => household.Name)
            .HasMaxLength(Domain.Household.NameMaxLength)
            .IsRequired();
    }
}
