using StaySphere.Domain.Common;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

public class TimeEntry : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public Guid? ShiftId { get; private set; }
    public DateTime ClockInUtc { get; private set; }
    public DateTime? ClockOutUtc { get; private set; }
    public bool IsApproved { get; private set; }

    private TimeEntry()
    {
        // EF Core materialization constructor.
    }

    public static TimeEntry ClockIn(Guid tenantId, Guid employeeId, Guid? shiftId = null) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        EmployeeId = employeeId,
        ShiftId = shiftId,
        ClockInUtc = DateTime.UtcNow
    };

    public void ClockOut()
    {
        if (ClockOutUtc is not null)
        {
            throw new DomainException("This time entry has already been clocked out.");
        }

        ClockOutUtc = DateTime.UtcNow;
    }

    public void Approve()
    {
        if (ClockOutUtc is null)
        {
            throw new DomainException("Cannot approve a time entry that hasn't been clocked out yet.");
        }

        IsApproved = true;
    }

    public double? ActualHours => ClockOutUtc is null ? null : (ClockOutUtc.Value - ClockInUtc).TotalHours;
}
