using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Guests;

public static class GuestsEndpoints
{
    public static void MapGuests(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/guests");

        group.MapGet("/", Search)
            .Produces<Application.Common.PagedResult<GuestSummaryDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/{id:guid}", GetProfile)
            .Produces<GuestProfileDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPut("/{id:guid}", UpdateContactInfo)
            .Produces<GuestProfileDto>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> Search(
        [AsParameters] SearchGuestsQuery query, IGuestService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, query.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.SearchAsync(query.Search, query.Page, query.PageSize, ct));
    }

    private static async Task<IResult> GetProfile(
        Guid id, Guid propertyId, IGuestService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await service.GetProfileAsync(id, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> UpdateContactInfo(
        Guid id, UpdateGuestRequest request, IGuestService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Receptionist))
        {
            return TypedResults.Forbid();
        }

        var result = await service.UpdateContactInfoAsync(id, request.Phone, request.Notes, ct);
        return result.Succeeded ? TypedResults.Ok(result.Value) : result.ToProblem();
    }
}
