using System.Security.Claims;
using StaySphere.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class GetAvailabilityEndpoint
{
    public static void MapGetAvailability(this IEndpointRouteBuilder app)
    {
        app.MapGet("/availability", Handle)
            .Produces<IReadOnlyList<RoomTypeAvailabilityDto>>()
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Handle(
        [AsParameters] AvailabilityQuery query, IReservationService reservationService,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        // Lowest StaffRole tier: any staff member assigned to the property can check availability.
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, query.PropertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        var results = await reservationService.GetAvailabilityAsync(query, ct);
        return TypedResults.Ok(results);
    }
}
