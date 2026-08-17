using System.Security.Claims;
using StaySphere.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class CheckOutReservationEndpoint
{
    public static void MapCheckOutReservation(this IEndpointRouteBuilder app)
    {
        app.MapPost("/{id:guid}/check-out", Handle)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Handle(
        Guid id, IReservationService reservationService, IAuthorizationService authorizationService,
        ClaimsPrincipal user, CancellationToken ct)
    {
        var existing = await reservationService.GetByIdAsync(id, ct);
        if (!existing.Succeeded)
        {
            return existing.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, existing.Value!.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await reservationService.CheckOutAsync(id, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }
}
