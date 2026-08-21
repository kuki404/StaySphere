using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface ISchedulingService
{
    Task<IReadOnlyList<EmployeeDto>> GetEmployeesAsync(Guid propertyId, CancellationToken ct = default);

    /// <summary>The Employee row (if any) linking the given user to this property — lets a staff member self-serve clock-in/out without the Manager-gated full employee list.</summary>
    Task<EmployeeDto?> GetMyEmployeeAsync(Guid propertyId, Guid userId, CancellationToken ct = default);

    /// <summary>The employee's currently-open (not yet clocked out) time entry, if any.</summary>
    Task<TimeEntryDto?> GetOpenTimeEntryAsync(Guid employeeId, CancellationToken ct = default);


    /// <summary>Rejects the shift with Conflict if it overlaps another shift for the same employee, violates minimum rest, or pushes the employee's calendar week over MaxWeeklyHours.</summary>
    Task<Result<ShiftDto>> CreateShiftAsync(CreateShiftRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<ShiftDto>> GetShiftsForWeekAsync(Guid propertyId, DateOnly weekStart, CancellationToken ct = default);

    Task<Result> CancelShiftAsync(Guid shiftId, CancellationToken ct = default);

    Task<Result<TimeEntryDto>> ClockInAsync(ClockInRequest request, CancellationToken ct = default);

    Task<Result<TimeEntryDto>> ClockOutAsync(Guid timeEntryId, CancellationToken ct = default);

    Task<IReadOnlyList<LabourCostDto>> GetLabourCostForWeekAsync(Guid propertyId, DateOnly weekStart, CancellationToken ct = default);
}
