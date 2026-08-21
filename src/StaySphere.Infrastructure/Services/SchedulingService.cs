using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Exceptions;
using StaySphere.Application.Services;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// The cross-shift invariants Shift itself can't check on its own (it has no visibility into
/// sibling rows) — the same overlap-check shape as BookIt's booking collision check, reused on a
/// different axis, plus minimum rest and a weekly hours cap.
/// </summary>
public class SchedulingService(StaySphereDbContext db) : ISchedulingService
{
    public async Task<IReadOnlyList<EmployeeDto>> GetEmployeesAsync(Guid propertyId, CancellationToken ct = default) =>
        // OrderBy before the Join, not after: EF Core fails to translate an OrderBy applied to a
        // positional-record projection built by a Join — the same InvalidOperationException
        // GetShiftsForWeekAsync hit, only caught by actually running the query.
        await db.Employees.AsNoTracking()
            .Where(e => e.PropertyId == propertyId)
            .OrderBy(e => e.Position)
            .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new EmployeeDto(e.Id, u.DisplayName, e.Position, e.HourlyRate.Amount, e.HourlyRate.Currency))
            .ToListAsync(ct);

    public async Task<EmployeeDto?> GetMyEmployeeAsync(Guid propertyId, Guid userId, CancellationToken ct = default) =>
        await db.Employees.AsNoTracking()
            .Where(e => e.PropertyId == propertyId && e.UserId == userId)
            .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new EmployeeDto(e.Id, u.DisplayName, e.Position, e.HourlyRate.Amount, e.HourlyRate.Currency))
            .FirstOrDefaultAsync(ct);

    public async Task<TimeEntryDto?> GetOpenTimeEntryAsync(Guid employeeId, CancellationToken ct = default)
    {
        var entry = await db.TimeEntries.AsNoTracking()
            .Where(t => t.EmployeeId == employeeId && t.ClockOutUtc == null)
            .OrderByDescending(t => t.ClockInUtc)
            .FirstOrDefaultAsync(ct);

        return entry is null ? null : ToDto(entry);
    }

    public async Task<Result<ShiftDto>> CreateShiftAsync(CreateShiftRequest request, CancellationToken ct = default)
    {
        var employee = await db.Employees.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == request.EmployeeId && e.PropertyId == request.PropertyId, ct);
        if (employee is null)
        {
            return Result<ShiftDto>.Failure("Employee not found for this property.", ResultErrorType.NotFound);
        }

        // A window wide enough to catch every rest-period and overlap violation: shifts starting
        // up to MinimumRestHours before the new shift, through shifts ending up to
        // MinimumRestHours after it.
        var windowStart = request.StartUtc.AddHours(-Shift.MinimumRestHours - Shift.MaxShiftHours);
        var windowEnd = request.EndUtc.AddHours(Shift.MinimumRestHours + Shift.MaxShiftHours);

        var siblingShifts = await db.Shifts.AsNoTracking()
            .Where(s => s.EmployeeId == request.EmployeeId && s.Status != Domain.Enums.ShiftStatus.Cancelled
                        && s.StartUtc < windowEnd && s.EndUtc > windowStart)
            .ToListAsync(ct);

        foreach (var sibling in siblingShifts)
        {
            if (sibling.OverlapsWith(request.StartUtc, request.EndUtc))
            {
                return Result<ShiftDto>.Failure(
                    $"This shift overlaps an existing shift from {sibling.StartUtc:g} to {sibling.EndUtc:g}.", ResultErrorType.Conflict);
            }

            var restBeforeNew = sibling.RestHoursBefore(request.StartUtc);
            if (sibling.EndUtc <= request.StartUtc && restBeforeNew < Shift.MinimumRestHours)
            {
                return Result<ShiftDto>.Failure(
                    $"Only {restBeforeNew:0.0} hours of rest before this shift; {Shift.MinimumRestHours} required.", ResultErrorType.Conflict);
            }

            var restAfterNew = (sibling.StartUtc - request.EndUtc).TotalHours;
            if (request.EndUtc <= sibling.StartUtc && restAfterNew < Shift.MinimumRestHours)
            {
                return Result<ShiftDto>.Failure(
                    $"Only {restAfterNew:0.0} hours of rest after this shift; {Shift.MinimumRestHours} required.", ResultErrorType.Conflict);
            }
        }

        // Deliberately a SEPARATE query from siblingShifts above: that window only spans
        // +/-(MinimumRestHours + MaxShiftHours) around the new shift for the overlap/rest checks,
        // which is far narrower than a calendar week — reusing it here silently undercounted the
        // week's hours for any pair of shifts more than ~24h apart, so a shift that should have
        // been rejected for exceeding the weekly cap was let through. Caught only by an
        // integration test spanning a full 7-day rota, not by `dotnet build`.
        var weekStart = StartOfIsoWeek(DateOnly.FromDateTime(request.StartUtc));
        var weekEnd = weekStart.AddDays(7);
        var weekRangeStart = weekStart.ToDateTime(TimeOnly.MinValue);
        var weekRangeEnd = weekEnd.ToDateTime(TimeOnly.MinValue);

        var weeklyHoursSoFar = await db.Shifts.AsNoTracking()
            .Where(s => s.EmployeeId == request.EmployeeId && s.Status != Domain.Enums.ShiftStatus.Cancelled
                        && s.StartUtc >= weekRangeStart && s.StartUtc < weekRangeEnd)
            .Select(s => new { s.StartUtc, s.EndUtc })
            .ToListAsync(ct);
        var weeklyHours = weeklyHoursSoFar.Sum(s => (s.EndUtc - s.StartUtc).TotalHours);

        var newShiftHours = (request.EndUtc - request.StartUtc).TotalHours;
        if (weeklyHours + newShiftHours > Shift.MaxWeeklyHours)
        {
            return Result<ShiftDto>.Failure(
                $"This shift would put {employee.Position} over the {Shift.MaxWeeklyHours}-hour weekly cap " +
                $"({weeklyHours:0.0}h already scheduled).", ResultErrorType.Conflict);
        }

        var shift = Shift.Create(employee.TenantId, request.PropertyId, request.EmployeeId, request.StartUtc, request.EndUtc, request.Position);
        db.Shifts.Add(shift);
        await db.SaveChangesAsync(ct);

        var displayName = await GetEmployeeDisplayNameAsync(employee.UserId, ct);
        return Result<ShiftDto>.Success(ToDto(shift, displayName));
    }

    public async Task<IReadOnlyList<ShiftDto>> GetShiftsForWeekAsync(Guid propertyId, DateOnly weekStart, CancellationToken ct = default)
    {
        var weekEnd = weekStart.AddDays(7);
        var rangeStart = weekStart.ToDateTime(TimeOnly.MinValue);
        var rangeEnd = weekEnd.ToDateTime(TimeOnly.MinValue);

        // Ordering before the joins, not after: EF Core failed to translate an OrderBy applied to
        // the final ShiftDto projection here (a chained-Join + positional-record-constructor
        // shape it couldn't push down into SQL), throwing InvalidOperationException at runtime —
        // caught only by actually running this query, not by `dotnet build`.
        return await db.Shifts.AsNoTracking()
            .Where(s => s.PropertyId == propertyId && s.StartUtc >= rangeStart && s.StartUtc < rangeEnd)
            .OrderBy(s => s.StartUtc)
            .Join(db.Employees, s => s.EmployeeId, e => e.Id, (s, e) => new { Shift = s, e.UserId })
            .Join(db.Users, x => x.UserId, u => u.Id, (x, u) => new ShiftDto(
                x.Shift.Id, x.Shift.EmployeeId, u.DisplayName, x.Shift.StartUtc, x.Shift.EndUtc,
                x.Shift.Position, x.Shift.Status.ToString(), x.Shift.ScheduledHours))
            .ToListAsync(ct);
    }

    public async Task<Result> CancelShiftAsync(Guid shiftId, CancellationToken ct = default)
    {
        var shift = await db.Shifts.FirstOrDefaultAsync(s => s.Id == shiftId, ct);
        if (shift is null)
        {
            return Result.Failure("Shift not found.", ResultErrorType.NotFound);
        }

        try
        {
            shift.Cancel();
        }
        catch (DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<TimeEntryDto>> ClockInAsync(ClockInRequest request, CancellationToken ct = default)
    {
        var employee = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
        if (employee is null)
        {
            return Result<TimeEntryDto>.Failure("Employee not found.", ResultErrorType.NotFound);
        }

        var alreadyClockedIn = await db.TimeEntries.AsNoTracking()
            .AnyAsync(t => t.EmployeeId == request.EmployeeId && t.ClockOutUtc == null, ct);
        if (alreadyClockedIn)
        {
            return Result<TimeEntryDto>.Failure("This employee is already clocked in.", ResultErrorType.Conflict);
        }

        var entry = TimeEntry.ClockIn(employee.TenantId, request.EmployeeId, request.ShiftId);
        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);

        return Result<TimeEntryDto>.Success(ToDto(entry));
    }

    public async Task<Result<TimeEntryDto>> ClockOutAsync(Guid timeEntryId, CancellationToken ct = default)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(t => t.Id == timeEntryId, ct);
        if (entry is null)
        {
            return Result<TimeEntryDto>.Failure("Time entry not found.", ResultErrorType.NotFound);
        }

        try
        {
            entry.ClockOut();
        }
        catch (DomainException ex)
        {
            return Result<TimeEntryDto>.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);
        return Result<TimeEntryDto>.Success(ToDto(entry));
    }

    public async Task<IReadOnlyList<LabourCostDto>> GetLabourCostForWeekAsync(Guid propertyId, DateOnly weekStart, CancellationToken ct = default)
    {
        var weekEnd = weekStart.AddDays(7);
        var rangeStart = weekStart.ToDateTime(TimeOnly.MinValue);
        var rangeEnd = weekEnd.ToDateTime(TimeOnly.MinValue);

        var shifts = await db.Shifts.AsNoTracking()
            .Where(s => s.PropertyId == propertyId && s.StartUtc >= rangeStart && s.StartUtc < rangeEnd
                        && s.Status != Domain.Enums.ShiftStatus.Cancelled)
            .Select(s => new { s.EmployeeId, s.StartUtc, s.EndUtc })
            .ToListAsync(ct);

        var employees = await db.Employees.AsNoTracking()
            .Where(e => e.PropertyId == propertyId)
            .Join(db.Users, e => e.UserId, u => u.Id, (e, u) => new { e.Id, u.DisplayName, e.HourlyRate })
            .ToListAsync(ct);

        return shifts
            .GroupBy(s => s.EmployeeId)
            .Join(employees, g => g.Key, e => e.Id, (g, e) =>
            {
                var totalHours = g.Sum(s => (s.EndUtc - s.StartUtc).TotalHours);
                return new LabourCostDto(
                    e.Id, e.DisplayName, totalHours, (decimal)totalHours * e.HourlyRate.Amount, e.HourlyRate.Currency);
            })
            .OrderByDescending(dto => dto.TotalCost)
            .ToList();
    }

    private async Task<string> GetEmployeeDisplayNameAsync(Guid userId, CancellationToken ct) =>
        await db.Users.Where(u => u.Id == userId).Select(u => u.DisplayName).FirstAsync(ct);

    private static DateOnly StartOfIsoWeek(DateOnly date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-diff);
    }

    private static ShiftDto ToDto(Shift shift, string employeeDisplayName) => new(
        shift.Id, shift.EmployeeId, employeeDisplayName, shift.StartUtc, shift.EndUtc,
        shift.Position, shift.Status.ToString(), shift.ScheduledHours);

    private static TimeEntryDto ToDto(TimeEntry entry) =>
        new(entry.Id, entry.EmployeeId, entry.ClockInUtc, entry.ClockOutUtc, entry.IsApproved, entry.ActualHours);
}
