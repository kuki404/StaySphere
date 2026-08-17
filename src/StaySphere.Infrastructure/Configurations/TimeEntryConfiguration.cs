using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Configurations;

public class TimeEntryConfiguration : IEntityTypeConfiguration<TimeEntry>
{
    public void Configure(EntityTypeBuilder<TimeEntry> builder)
    {
        builder.ToTable("TimeEntries");
        builder.HasKey(t => t.Id);

        builder.HasOne<Employee>().WithMany().HasForeignKey(t => t.EmployeeId).OnDelete(DeleteBehavior.Cascade);

        // NoAction, not SetNull: Shift already cascades from Employee (see ShiftConfiguration), so
        // a second cascade path from TimeEntry->Shift->Employee alongside TimeEntry->Employee
        // directly is what SQL Server's cycle/multiple-cascade-path check rejects at migration
        // time. The service layer clears ShiftId itself before deleting a Shift if that's ever
        // needed; in practice shifts are cancelled, not deleted.
        builder.HasOne<Shift>().WithMany().HasForeignKey(t => t.ShiftId).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(t => new { t.EmployeeId, t.ClockInUtc });
    }
}
