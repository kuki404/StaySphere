using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A scheduled work shift. Overlap-per-employee and minimum-rest are invariants a caller must
/// check across *other* shifts for the same employee before calling <see cref="Create"/> — this
/// entity only validates what it can know about itself (start &lt; end, sane duration). See
/// SchedulingService for the cross-shift checks (the same shape as BookIt's booking overlap check,
/// reused on a different axis).
/// </summary>
public class Shift : IHasTenant
{
    public const int MaxShiftHours = 16;
    public const int MinimumRestHours = 8;

    /// <summary>EU Working Time Directive ceiling, averaged weekly. Checked by SchedulingService across an employee's shifts for the calendar week — this entity has no visibility into siblings, only its own duration.</summary>
    public const double MaxWeeklyHours = 48;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid EmployeeId { get; private set; }
    public DateTime StartUtc { get; private set; }
    public DateTime EndUtc { get; private set; }
    public string Position { get; private set; } = string.Empty;
    public ShiftStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Shift()
    {
        // EF Core materialization constructor.
    }

    public static Shift Create(
        Guid tenantId, Guid propertyId, Guid employeeId, DateTime startUtc, DateTime endUtc, string position)
    {
        if (startUtc >= endUtc)
        {
            throw new ArgumentException("Shift start must be before end.");
        }

        if ((endUtc - startUtc).TotalHours > MaxShiftHours)
        {
            throw new DomainException($"A shift cannot exceed {MaxShiftHours} hours.");
        }

        if (string.IsNullOrWhiteSpace(position))
        {
            throw new ArgumentException("Position is required.", nameof(position));
        }

        return new Shift
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            EmployeeId = employeeId,
            StartUtc = startUtc,
            EndUtc = endUtc,
            Position = position.Trim(),
            Status = ShiftStatus.Scheduled,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <summary>True if this shift's time range overlaps another's — used by SchedulingService against every other shift for the same employee.</summary>
    public bool OverlapsWith(DateTime otherStartUtc, DateTime otherEndUtc) =>
        StartUtc < otherEndUtc && otherStartUtc < EndUtc;

    /// <summary>Hours of rest between the end of this shift and the start of a candidate next shift.</summary>
    public double RestHoursBefore(DateTime nextShiftStartUtc) => (nextShiftStartUtc - EndUtc).TotalHours;

    public void Start()
    {
        if (Status != ShiftStatus.Scheduled)
        {
            throw new DomainException($"Cannot start a shift in '{Status}' status.");
        }

        Status = ShiftStatus.InProgress;
    }

    public void Complete()
    {
        if (Status != ShiftStatus.InProgress)
        {
            throw new DomainException($"Cannot complete a shift in '{Status}' status.");
        }

        Status = ShiftStatus.Completed;
    }

    public void MarkNoShow()
    {
        if (Status != ShiftStatus.Scheduled)
        {
            throw new DomainException($"Cannot mark a shift in '{Status}' status as a no-show.");
        }

        Status = ShiftStatus.NoShow;
    }

    public void Cancel()
    {
        if (Status is ShiftStatus.Completed or ShiftStatus.Cancelled)
        {
            throw new DomainException($"Cannot cancel a shift in '{Status}' status.");
        }

        Status = ShiftStatus.Cancelled;
    }

    public double ScheduledHours => (EndUtc - StartUtc).TotalHours;
}
