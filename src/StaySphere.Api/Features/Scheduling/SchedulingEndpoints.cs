using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Scheduling;

public static class SchedulingEndpoints
{
    public static void MapScheduling(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/scheduling");

        group.MapGet("/employees", GetEmployees)
            .Produces<IReadOnlyList<EmployeeDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        // Self-serve lookup, deliberately not Manager-gated like GetEmployees — any staff member
        // needs to find their own Employee row to clock themselves in/out.
        group.MapGet("/employees/me", GetMyEmployee)
            .Produces<EmployeeDto?>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/time-entries/open", GetOpenTimeEntry)
            .Produces<TimeEntryDto?>()
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/shifts", CreateShift)
            .Produces<ShiftDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/shifts", GetShiftsForWeek)
            .Produces<IReadOnlyList<ShiftDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/shifts/{id:guid}/cancel", CancelShift)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/time-entries/clock-in", ClockIn)
            .Produces<TimeEntryDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/time-entries/{id:guid}/clock-out", ClockOut)
            .Produces<TimeEntryDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/labour-cost", GetLabourCost)
            .Produces<IReadOnlyList<LabourCostDto>>()
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetEmployees(
        Guid propertyId, ISchedulingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetEmployeesAsync(propertyId, ct));
    }

    private static async Task<IResult> GetMyEmployee(
        Guid propertyId, ISchedulingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetMyEmployeeAsync(propertyId, user.GetUserId(), ct));
    }

    private static async Task<IResult> GetOpenTimeEntry(
        Guid employeeId, ISchedulingService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId).Select(e => new { e.PropertyId, e.UserId }).FirstOrDefaultAsync(ct);
        if (employee is null)
        {
            return TypedResults.NotFound(new { error = "Employee not found." });
        }

        var isSelf = employee.UserId == user.GetUserId();
        if (!isSelf && !await authorizationService.IsAuthorizedForPropertyAsync(user, employee.PropertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetOpenTimeEntryAsync(employeeId, ct));
    }

    // Manager minimum: rota planning and payroll-adjacent numbers are not a front-desk concern.
    private static async Task<IResult> CreateShift(
        CreateShiftRequest request, ISchedulingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.CreateShiftAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/scheduling/shifts/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> GetShiftsForWeek(
        Guid propertyId, DateOnly weekStart, ISchedulingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        // Any staff member can see the published rota for their own property.
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetShiftsForWeekAsync(propertyId, weekStart, ct));
    }

    // Manager minimum, matching CreateShift — cancelling a shift is a rota-planning action, not
    // something the employee it belongs to should be able to do unilaterally.
    private static async Task<IResult> CancelShift(
        Guid id, ISchedulingService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var propertyId = await db.Shifts.AsNoTracking()
            .Where(s => s.Id == id).Select(s => (Guid?)s.PropertyId).FirstOrDefaultAsync(ct);
        if (propertyId is null)
        {
            return TypedResults.NotFound(new { error = "Shift not found." });
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId.Value, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.CancelShiftAsync(id, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }

    // The request carries an arbitrary EmployeeId with no check at all before this fix — any
    // authenticated user could clock in as any employee, and labour cost is computed straight
    // from these rows. An employee may only clock themselves in; a Manager at that property may
    // clock in on someone else's behalf (e.g. an employee who forgot to badge in).
    private static async Task<IResult> ClockIn(
        ClockInRequest request, ISchedulingService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var employee = await db.Employees.AsNoTracking()
            .Where(e => e.Id == request.EmployeeId).Select(e => new { e.PropertyId, e.UserId }).FirstOrDefaultAsync(ct);
        if (employee is null)
        {
            return TypedResults.NotFound(new { error = "Employee not found." });
        }

        var isSelf = employee.UserId == user.GetUserId();
        if (!isSelf && !await authorizationService.IsAuthorizedForPropertyAsync(user, employee.PropertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.ClockInAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/scheduling/time-entries/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> ClockOut(
        Guid id, ISchedulingService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var entry = await db.TimeEntries.AsNoTracking()
            .Where(t => t.Id == id)
            .Join(db.Employees, t => t.EmployeeId, e => e.Id, (t, e) => new { e.PropertyId, e.UserId })
            .FirstOrDefaultAsync(ct);
        if (entry is null)
        {
            return TypedResults.NotFound(new { error = "Time entry not found." });
        }

        var isSelf = entry.UserId == user.GetUserId();
        if (!isSelf && !await authorizationService.IsAuthorizedForPropertyAsync(user, entry.PropertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.ClockOutAsync(id, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> GetLabourCost(
        Guid propertyId, DateOnly weekStart, ISchedulingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        // Accountant minimum: payroll cost numbers aren't front-desk/housekeeping visibility.
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Accountant))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetLabourCostForWeekAsync(propertyId, weekStart, ct));
    }
}
