using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Authorization;
using StaySphere.Application.Common;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reservations;

public static class ReservationsEndpoints
{
    public static void MapReservations(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reservations");

        group.MapCreateReservation();
        group.MapGetAvailability();
        group.MapGetReservation();
        group.MapConfirmReservation();
        group.MapCheckInReservation();
        group.MapCheckOutReservation();
        group.MapCancelReservation();
    }

    /// <summary>Shared error->HTTP translation for Result/Result&lt;T&gt; failures across every operation in this feature.</summary>
    internal static IResult ToProblem(this Result result) => result.ErrorType switch
    {
        ResultErrorType.NotFound => TypedResults.NotFound(new { error = result.Error }),
        ResultErrorType.Conflict => TypedResults.Conflict(new { error = result.Error }),
        ResultErrorType.Forbidden => TypedResults.Forbid(),
        _ => TypedResults.BadRequest(new { error = result.Error })
    };

    /// <summary>Resource-based check against the real StaffAssignment row for this property — a role claim on the JWT is never sufficient on its own (docs/adr/0002).</summary>
    internal static async Task<bool> IsAuthorizedForPropertyAsync(
        this IAuthorizationService authorizationService, ClaimsPrincipal user, Guid propertyId, StaffRole minimumRole, bool exactMatch = false)
    {
        var result = await authorizationService.AuthorizeAsync(user, propertyId, new StaffRoleRequirement(minimumRole, exactMatch));
        return result.Succeeded;
    }
}
