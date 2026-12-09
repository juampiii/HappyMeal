using Happymeal.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Happymeal.Infrastructure.Database.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();

        builder.Property(token => token.TokenHash)
            .HasMaxLength(RefreshToken.TokenHashMaxLength)
            .IsRequired();
        builder.HasIndex(token => token.TokenHash).IsUnique();

        // No foreign key to the member: removing a member must not delete the token, so a later refresh
        // is answered as "not a member" instead of "invalid token".
        builder.Property(token => token.MemberId).IsRequired();
        builder.HasIndex(token => token.MemberId);

        builder.Property(token => token.DisplayName)
            .HasMaxLength(RefreshToken.DisplayNameMaxLength);

        builder.Property(token => token.Revision).IsRowVersion();
    }
}
