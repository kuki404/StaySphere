using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Scheduling;

public static class SchedulingEndpoints
{
    public static void MapScheduling(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/scheduling");

        group.MapGet("/employees", GetEmployees)
            .Produces<IReadOnlyList<EmployeeDto>>()
            .Produces(StatusCodes.Status403Forbidden);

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

    private static async Task<IResult> CancelShift(Guid id, ISchedulingService service, CancellationToken ct)
    {
        var result = await service.CancelShiftAsync(id, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }

    private static async Task<IResult> ClockIn(ClockInRequest request, ISchedulingService service, CancellationToken ct)
    {
        var result = await service.ClockInAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/scheduling/time-entries/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> ClockOut(Guid id, ISchedulingService service, CancellationToken ct)
    {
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
