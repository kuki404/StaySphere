using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class GetFrontDeskSummaryEndpoint
{
    public static void MapGetFrontDeskSummary(this IEndpointRouteBuilder app)
    {
        app.MapGet("/front-desk", Handle)
            .Produces<FrontDeskSummaryDto>()
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Handle(
        Guid propertyId, DateOnly businessDate, IReservationService reservationService,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await reservationService.GetFrontDeskSummaryAsync(propertyId, businessDate, ct));
    }
}
