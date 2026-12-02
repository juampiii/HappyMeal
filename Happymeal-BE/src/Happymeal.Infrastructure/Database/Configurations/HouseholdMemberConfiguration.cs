using Happymeal.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Happymeal.Infrastructure.Database.Configurations;

internal sealed class HouseholdMemberConfiguration : IEntityTypeConfiguration<HouseholdMember>
{
    public void Configure(EntityTypeBuilder<HouseholdMember> builder)
    {
        builder.ToTable("HouseholdMembers");

        builder.HasKey(member => member.Id);
        builder.Property(member => member.Id).ValueGeneratedNever();

        builder.Property(member => member.Email)
            .HasMaxLength(HouseholdMember.EmailMaxLength)
            .IsRequired();
        builder.HasIndex(member => member.Email).IsUnique();

        builder.HasOne<Domain.Household>()
            .WithMany()
            .HasForeignKey(member => member.HouseholdId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
