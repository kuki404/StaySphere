using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class RoomTypeConfiguration : IEntityTypeConfiguration<RoomType>
{
    public void Configure(EntityTypeBuilder<RoomType> builder)
    {
        builder.ToTable("RoomTypes");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Name).IsRequired().HasMaxLength(200);
        builder.Property(r => r.Description).HasMaxLength(2000);
        builder.Property(r => r.Amenities).HasMaxLength(1000);

        builder.ComplexProperty(r => r.BaseRate, money =>
        {
            money.Property(m => m.Amount).HasColumnName("BaseRateAmount").HasColumnType("decimal(18,2)");
            money.Property(m => m.Currency).HasColumnName("BaseRateCurrency").HasMaxLength(3);
        });

        builder.HasOne<Property>().WithMany().HasForeignKey(r => r.PropertyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.PropertyId, r.TenantId });
    }
}
