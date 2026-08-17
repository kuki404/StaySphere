using System.Security.Claims;
using StaySphere.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class GetReservationEndpoint
{
    public static void MapGetReservation(this IEndpointRouteBuilder app)
    {
        app.MapGet("/{id:guid}", Handle)
            .Produces<ReservationDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Handle(
        Guid id, IReservationService reservationService, IAuthorizationService authorizationService,
        ClaimsPrincipal user, CancellationToken ct)
    {
        var result = await reservationService.GetByIdAsync(id, ct);
        if (!result.Succeeded)
        {
            // Returning 404 for "not found" without first resolving PropertyId keeps a nonexistent
            // reservation and one that exists at another property indistinguishable to the caller.
            return result.ToProblem();
        }

        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, result.Value!.PropertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(result.Value);
    }
}
