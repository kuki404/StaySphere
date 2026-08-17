using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.TokenHash).IsRequired().HasMaxLength(88); // base64 of a 64-byte SHA-256 hash

        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.FamilyId);

        // Backs the background purge job (Infrastructure/BackgroundJobs) that clears out expired,
        // long-revoked rows so the table doesn't grow unbounded.
        builder.HasIndex(t => new { t.UserId, t.RevokedAtUtc }).HasFilter("[RevokedAtUtc] IS NULL");
    }
}
