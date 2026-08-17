using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IMaintenanceService
{
    /// <summary>
    /// When request.MakesRoomUnusable is true, this does three things in one transaction: creates
    /// the ticket, flips the room out of order, and decrements RoomTypeInventory.Allotment for
    /// that room type's future ledger rows — the cross-module link described in docs/adr/0001 and
    /// the plan's domain model section.
    /// </summary>
    Task<Result<MaintenanceTicketDto>> CreateTicketAsync(CreateMaintenanceTicketRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<MaintenanceTicketDto>> GetOpenTicketsAsync(Guid propertyId, CancellationToken ct = default);

    Task<Result> AssignAsync(Guid ticketId, Guid userId, CancellationToken ct = default);

    /// <summary>Reverses the out-of-order flag and restores the inventory allotment when the ticket that caused it is resolved.</summary>
    Task<Result> ResolveAsync(Guid ticketId, CancellationToken ct = default);
}
