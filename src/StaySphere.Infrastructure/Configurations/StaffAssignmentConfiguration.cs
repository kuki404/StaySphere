using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class StaffAssignmentConfiguration : IEntityTypeConfiguration<StaffAssignment>
{
    public void Configure(EntityTypeBuilder<StaffAssignment> builder)
    {
        builder.ToTable("StaffAssignments");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Role).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Property>().WithMany().HasForeignKey(a => a.PropertyId).OnDelete(DeleteBehavior.Cascade);

        // One role per (user, property) — reassigning a role updates the existing row rather than
        // stacking a second one, which is what StaffRoleAuthorizationHandler's single-row lookup assumes.
        builder.HasIndex(a => new { a.UserId, a.PropertyId }).IsUnique();
        builder.HasIndex(a => a.TenantId);
    }
}
