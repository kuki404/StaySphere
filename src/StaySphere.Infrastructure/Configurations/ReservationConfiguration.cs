using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.ConfirmationCode).IsRequired().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.HasOne<Guest>().WithMany().HasForeignKey(r => r.GuestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RoomType>().WithMany().HasForeignKey(r => r.RoomTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RatePlan>().WithMany().HasForeignKey(r => r.RatePlanId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => r.ConfirmationCode).IsUnique();
        builder.HasIndex(r => new { r.PropertyId, r.CheckInDate, r.CheckOutDate });

        // The status-not-cancelled filtered index backs "today's arrivals/departures" and the
        // front-desk dashboard's live-count queries, mirroring BookIt's Bookings index pattern.
        // SQL Server filtered-index predicates don't support NOT/NOT IN — <> + AND is the
        // supported equivalent.
        builder.HasIndex(r => new { r.PropertyId, r.Status })
            .HasFilter("[Status] <> 'Cancelled' AND [Status] <> 'NoShow'");
    }
}
