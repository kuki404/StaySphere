using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

/// <summary>The availability ledger — see docs/adr/0001. The unique index and CHECK constraint are
/// the last line of defense for the invariant InventoryService's conditional UPDATE enforces on the
/// hot path: they make the invariant survive even a bug in the service layer.</summary>
public class RoomTypeInventoryConfiguration : IEntityTypeConfiguration<RoomTypeInventory>
{
    public void Configure(EntityTypeBuilder<RoomTypeInventory> builder)
    {
        builder.ToTable("RoomTypeInventories", t =>
            t.HasCheckConstraint("CK_RoomTypeInventory_SoldWithinBounds", "[Sold] >= 0"));

        builder.HasKey(i => i.Id);

        builder.HasOne<RoomType>().WithMany().HasForeignKey(i => i.RoomTypeId).OnDelete(DeleteBehavior.Restrict);

        // One row per (property, room type, night) — this is the ledger's primary access pattern
        // (InventoryService.CheckAndSellAsync's ExecuteUpdateAsync filters on exactly this triple)
        // and the constraint that makes a duplicate ledger row for the same night impossible.
        builder.HasIndex(i => new { i.PropertyId, i.RoomTypeId, i.Date }).IsUnique();
    }
}
