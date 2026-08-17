using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class ReservationNightConfiguration : IEntityTypeConfiguration<ReservationNight>
{
    public void Configure(EntityTypeBuilder<ReservationNight> builder)
    {
        builder.ToTable("ReservationNights");
        builder.HasKey(n => n.Id);

        builder.ComplexProperty(n => n.PriceSnapshot, money =>
        {
            money.Property(m => m.Amount).HasColumnName("PriceAmount").HasColumnType("decimal(18,2)");
            money.Property(m => m.Currency).HasColumnName("PriceCurrency").HasMaxLength(3);
        });

        builder.HasOne<Reservation>().WithMany().HasForeignKey(n => n.ReservationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(n => new { n.ReservationId, n.Date }).IsUnique();
    }
}
