using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class GuestConfiguration : IEntityTypeConfiguration<Guest>
{
    public void Configure(EntityTypeBuilder<Guest> builder)
    {
        builder.ToTable("Guests");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.FirstName).IsRequired().HasMaxLength(200);
        builder.Property(g => g.LastName).IsRequired().HasMaxLength(200);
        builder.Property(g => g.Email).IsRequired().HasMaxLength(320);
        builder.Property(g => g.Phone).HasMaxLength(50);
        builder.Property(g => g.Notes).HasMaxLength(2000);

        builder.HasIndex(g => new { g.TenantId, g.Email });
    }
}
