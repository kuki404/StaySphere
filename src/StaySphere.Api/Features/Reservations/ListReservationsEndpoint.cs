using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

/// <summary>
/// The general reservations list — every filter optional. Without this, a Pending booking (the
/// status every new reservation starts in) was findable NOWHERE in the app: the front-desk
/// dashboard's arrivals tile only shows Confirmed reservations for today, and there was no other
/// list page at all. Confirmed live: a reservation booked for today, in Pending status, showed
/// zero arrivals — this endpoint is what makes it findable and confirmable.
/// </summary>
public static class ListReservationsEndpoint
{
    public static void MapListReservations(this IEndpointRouteBuilder app)
    {
        app.MapGet("/", Handle)
            .Produces<PagedResult<ReservationSummaryDto>>()
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Handle(
        [AsParameters] ListReservationsQuery query, IReservationService reservationService,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, query.PropertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await reservationService.ListAsync(query, ct));
    }
}
