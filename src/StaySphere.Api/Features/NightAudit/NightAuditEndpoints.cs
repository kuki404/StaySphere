using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.NightAudit;

public static class NightAuditEndpoints
{
    public static void MapNightAudit(this IEndpointRouteBuilder app)
    {
        // Manual trigger for ops (or for a demo) and the direct target for integration tests — the
        // background sweep in NightAuditBackgroundService calls the same idempotent service method,
        // so hitting this endpoint twice for the same business date is exactly as safe as two
        // overlapping sweep ticks would be.
        app.MapPost("/api/properties/{propertyId:guid}/night-audit", RunNightAudit)
            .Produces<NightAuditResultDto>()
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> RunNightAudit(
        Guid propertyId, INightAuditService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Manager))
        {
            return TypedResults.Forbid();
        }

        var result = await service.RunForPropertyAsync(propertyId, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }
}
