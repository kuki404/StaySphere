using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class AssignRoomEndpoint
{
    public static void MapAssignRoom(this IEndpointRouteBuilder app)
    {
        app.MapGet("/{id:guid}/assignable-rooms", GetAssignableRooms)
            .Produces<IReadOnlyList<AssignableRoomDto>>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden);

        app.MapPost("/{id:guid}/room-assignment", AssignRoom)
            .Produces<ReservationDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetAssignableRooms(
        Guid id, IReservationService reservationService, IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var reservation = await reservationService.GetByIdAsync(id, ct);
        if (!reservation.Succeeded)
        {
            return reservation.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, reservation.Value!.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await reservationService.GetAssignableRoomsAsync(id, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> AssignRoom(
        Guid id, AssignRoomRequest request, IReservationService reservationService,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        var reservation = await reservationService.GetByIdAsync(id, ct);
        if (!reservation.Succeeded)
        {
            return reservation.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, reservation.Value!.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await reservationService.AssignRoomAsync(id, request.RoomId, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }
}
