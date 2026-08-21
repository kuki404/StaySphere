using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Maintenance;

public static class MaintenanceEndpoints
{
    public static void MapMaintenance(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/maintenance/tickets");

        group.MapPost("/", CreateTicket)
            .Produces<MaintenanceTicketDto>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/", GetOpenTickets)
            .Produces<IReadOnlyList<MaintenanceTicketDto>>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost("/{id:guid}/assign/{userId:guid}", Assign)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/resolve", Resolve)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);
    }

    // Maintenance is the minimum tier here (rank 1) — a Housekeeper (rank 0) can see the board but
    // not open/manage tickets; every rank at or above Maintenance can.
    private static async Task<IResult> CreateTicket(
        CreateMaintenanceTicketRequest request, IMaintenanceService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, request.PropertyId, StaffRole.Maintenance))
        {
            return TypedResults.Forbid();
        }

        var result = await service.CreateTicketAsync(request, ct);
        return result.Succeeded ? TypedResults.Created($"/api/maintenance/tickets/{result.Value!.Id}", result.Value) : result.ToProblem();
    }

    private static async Task<IResult> GetOpenTickets(
        Guid propertyId, IMaintenanceService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Housekeeper))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetOpenTicketsAsync(propertyId, ct));
    }

    private static async Task<IResult> Assign(
        Guid id, Guid userId, IMaintenanceService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await IsAuthorizedForTicketAsync(db, authorizationService, user, id, ct))
        {
            return TypedResults.Forbid();
        }

        var result = await service.AssignAsync(id, userId, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }

    private static async Task<IResult> Resolve(
        Guid id, IMaintenanceService service, StaySphereDbContext db,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await IsAuthorizedForTicketAsync(db, authorizationService, user, id, ct))
        {
            return TypedResults.Forbid();
        }

        var result = await service.ResolveAsync(id, ct);
        return result.Succeeded ? TypedResults.NoContent() : result.ToProblem();
    }

    private static async Task<bool> IsAuthorizedForTicketAsync(
        StaySphereDbContext db, IAuthorizationService authorizationService, ClaimsPrincipal user, Guid ticketId, CancellationToken ct)
    {
        var propertyId = await db.MaintenanceTickets.AsNoTracking()
            .Where(t => t.Id == ticketId).Select(t => (Guid?)t.PropertyId).FirstOrDefaultAsync(ct);

        return propertyId is not null && await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId.Value, StaffRole.Maintenance);
    }
}
