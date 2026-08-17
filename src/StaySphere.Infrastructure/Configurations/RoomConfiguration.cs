using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("Rooms");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Number).IsRequired().HasMaxLength(20);
        builder.Property(r => r.HousekeepingStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.OutOfOrderReason).HasMaxLength(500);

        builder.HasOne<RoomType>().WithMany().HasForeignKey(r => r.RoomTypeId).OnDelete(DeleteBehavior.Restrict);

        // A room number is unique within its property, not globally.
        builder.HasIndex(r => new { r.PropertyId, r.Number }).IsUnique();
        builder.HasIndex(r => r.RoomTypeId);
    }
}
