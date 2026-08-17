using System.Security.Claims;
using StaySphere.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class CreateReservationEndpoint
{
    public static void MapCreateReservation(this IEndpointRouteBuilder app)
    {
        app.MapPost("/", Handle)
            .Produces<ReservationDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem();
    }

    private static async Task<IResult> Handle(
        CreateReservationRequest request, IReservationService reservationService,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await reservationService.CreateAsync(request, ct);

        return result.Succeeded
            ? TypedResults.Created($"/api/reservations/{result.Value!.Id}", result.Value)
            : result.ToProblem();
    }
}
