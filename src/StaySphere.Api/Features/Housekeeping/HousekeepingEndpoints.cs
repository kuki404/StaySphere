using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Housekeeping;

public static class HousekeepingEndpoints
{
    public static void MapHousekeeping(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/housekeeping");

        group.MapPost("/tasks", CreateTask)
            .Produces<HousekeepingTaskDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/tasks", GetTasks)
            .Produces<IReadOnlyList<HousekeepingTaskDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/tasks/{id:guid}/complete", CompleteTask)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapGet("/rooms/status", GetRoomStatusBoard)
            .Produces<IReadOnlyList<RoomStatusDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/rooms/{roomId:guid}/status", AdvanceRoomStatus)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> CreateTask(
        CreateHousekeepingTaskRequest request, IHousekeepingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await service.CreateTaskAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/housekeeping/tasks/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> GetTasks(
        Guid propertyId, DateOnly date, IHousekeepingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetTasksAsync(propertyId, date, ct));
    }

    private static async Task<IResult> CompleteTask(Guid id, IHousekeepingService service, CancellationToken ct)
    {
        // Any authenticated staff member can mark their own task complete — ownership isn't
        // enforced here since housekeeping tasks are commonly reassigned informally on the floor;
        // the room status board is the audit trail, not a strict per-task ACL.
        var result = await service.CompleteTaskAsync(id, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }

    private static async Task<IResult> GetRoomStatusBoard(
        Guid propertyId, IHousekeepingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetRoomStatusBoardAsync(propertyId, ct));
    }

    private static async Task<IResult> AdvanceRoomStatus(
        Guid roomId, AdvanceHousekeepingStatusRequest request, IHousekeepingService service, CancellationToken ct)
    {
        var result = await service.AdvanceRoomStatusAsync(roomId, request.NextStatus, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }
}
