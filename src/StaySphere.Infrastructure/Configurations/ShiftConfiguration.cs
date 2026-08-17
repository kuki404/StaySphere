using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class ShiftConfiguration : IEntityTypeConfiguration<Shift>
{
    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.ToTable("Shifts");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Position).IsRequired().HasMaxLength(100);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Employee>().WithMany().HasForeignKey(s => s.EmployeeId).OnDelete(DeleteBehavior.Cascade);

        // Backs both the rota grid (by property/date) and SchedulingService's overlap check, which
        // scans every other shift for the same employee around a candidate time range.
        builder.HasIndex(s => new { s.EmployeeId, s.StartUtc, s.EndUtc });
        builder.HasIndex(s => new { s.PropertyId, s.StartUtc });
    }
}
