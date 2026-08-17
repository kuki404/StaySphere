using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;
using StaySphere.Infrastructure.Caching;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// The cross-module link the plan calls out: resolving a ticket as "room unusable" touches three
/// aggregates — MaintenanceTicket, Room, RoomTypeInventory — in one transaction. Scope note: the
/// allotment adjustment applies to the room type's ledger rows from the property's current
/// business date forward through however far the ledger already extends (it never creates new
/// rows) — a room reported broken doesn't retroactively un-sell nights already booked in the past.
/// </summary>
public class MaintenanceService(StaySphereDbContext db, AvailabilityCache availabilityCache) : IMaintenanceService
{
    public async Task<Result<MaintenanceTicketDto>> CreateTicketAsync(CreateMaintenanceTicketRequest request, CancellationToken ct = default)
    {
        if (!Enum.TryParse<MaintenanceTicketPriority>(request.Priority, out var priority))
        {
            return Result<MaintenanceTicketDto>.Failure("Invalid priority.");
        }

        var property = await db.Properties.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PropertyId, ct);
        if (property is null)
        {
            return Result<MaintenanceTicketDto>.Failure("Property not found.", ResultErrorType.NotFound);
        }

        Room? room = null;
        if (request.RoomId is not null)
        {
            room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == request.RoomId && r.PropertyId == request.PropertyId, ct);
            if (room is null)
            {
                return Result<MaintenanceTicketDto>.Failure("Room not found for this property.", ResultErrorType.NotFound);
            }
        }

        var ticket = MaintenanceTicket.Create(
            property.TenantId, request.PropertyId, request.Area ?? string.Empty, request.Description, priority,
            request.RoomId, request.MakesRoomUnusable);
        db.MaintenanceTickets.Add(ticket);

        if (request.MakesRoomUnusable && room is not null)
        {
            room.SetOutOfOrder(true, request.Description);

            await db.RoomTypeInventories
                .Where(i => i.PropertyId == request.PropertyId && i.RoomTypeId == room.RoomTypeId && i.Date >= property.CurrentBusinessDate)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Allotment, i => i.Allotment - 1), ct);
        }

        await db.SaveChangesAsync(ct);

        if (request.MakesRoomUnusable && room is not null)
        {
            await availabilityCache.InvalidateAsync(request.PropertyId, ct);
        }

        return Result<MaintenanceTicketDto>.Success(ToDto(ticket));
    }

    public async Task<IReadOnlyList<MaintenanceTicketDto>> GetOpenTicketsAsync(Guid propertyId, CancellationToken ct = default) =>
        await db.MaintenanceTickets.AsNoTracking()
            .Where(t => t.PropertyId == propertyId && t.Status != MaintenanceTicketStatus.Resolved && t.Status != MaintenanceTicketStatus.Cancelled)
            .Select(t => new MaintenanceTicketDto(
                t.Id, t.PropertyId, t.RoomId, t.Area, t.Description, t.Priority.ToString(), t.Status.ToString(),
                t.MakesRoomUnusable, t.AssignedToUserId))
            .ToListAsync(ct);

    public async Task<Result> AssignAsync(Guid ticketId, Guid userId, CancellationToken ct = default)
    {
        var ticket = await db.MaintenanceTickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);
        if (ticket is null)
        {
            return Result.Failure("Ticket not found.", ResultErrorType.NotFound);
        }

        try
        {
            ticket.Assign(userId);
        }
        catch (DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> ResolveAsync(Guid ticketId, CancellationToken ct = default)
    {
        var ticket = await db.MaintenanceTickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);
        if (ticket is null)
        {
            return Result.Failure("Ticket not found.", ResultErrorType.NotFound);
        }

        try
        {
            ticket.Resolve();
        }
        catch (DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        if (ticket.MakesRoomUnusable && ticket.RoomId is { } roomId)
        {
            var property = await db.Properties.AsNoTracking().FirstAsync(p => p.Id == ticket.PropertyId, ct);
            var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);

            if (room is not null)
            {
                room.SetOutOfOrder(false);

                await db.RoomTypeInventories
                    .Where(i => i.PropertyId == ticket.PropertyId && i.RoomTypeId == room.RoomTypeId && i.Date >= property.CurrentBusinessDate)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Allotment, i => i.Allotment + 1), ct);
            }
        }

        await db.SaveChangesAsync(ct);

        if (ticket.MakesRoomUnusable)
        {
            await availabilityCache.InvalidateAsync(ticket.PropertyId, ct);
        }

        return Result.Success();
    }

    private static MaintenanceTicketDto ToDto(MaintenanceTicket ticket) => new(
        ticket.Id, ticket.PropertyId, ticket.RoomId, ticket.Area, ticket.Description,
        ticket.Priority.ToString(), ticket.Status.ToString(), ticket.MakesRoomUnusable, ticket.AssignedToUserId);
}
