using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Inventory;

public static class InventoryEndpoints
{
    public static void MapInventory(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory");

        // Manager-only: opening up more sellable inventory is a revenue-management decision, not a front-desk one.
        group.MapPost("/allotment", AdjustAllotment)
            .Produces<AdjustAllotmentResultDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> AdjustAllotment(
        AdjustAllotmentRequest request, IInventoryService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.AdjustAllotmentAsync(request, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }
}
