using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class FolioConfiguration : IEntityTypeConfiguration<Folio>
{
    public void Configure(EntityTypeBuilder<Folio> builder)
    {
        builder.ToTable("Folios");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Currency).IsRequired().HasMaxLength(3);

        builder.HasOne<Reservation>().WithMany().HasForeignKey(f => f.ReservationId).OnDelete(DeleteBehavior.Restrict);

        // Charges are always loaded through their owning Folio's aggregate root — projected via
        // Application/Mapping, never queried as a bare DbSet<FolioCharge> in a feature slice.
        builder.HasMany(f => f.Charges).WithOne().HasForeignKey(c => c.FolioId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(f => f.Charges).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(f => f.ReservationId).IsUnique();
    }
}
