using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A maintenance issue, optionally tied to a specific Room. When a ticket for a room is opened
/// with <see cref="MakesRoomUnusable"/> true, MaintenanceService (Infrastructure) — in the same
/// transaction as saving this entity — flips Room.IsOutOfOrder and decrements
/// RoomTypeInventory.Allotment for the affected dates. That cross-module link lives in the service,
/// not here, because it spans three aggregates; this entity only knows its own state machine.
/// </summary>
public class MaintenanceTicket : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid? RoomId { get; private set; }
    public string Area { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public MaintenanceTicketPriority Priority { get; private set; }
    public MaintenanceTicketStatus Status { get; private set; }
    public bool MakesRoomUnusable { get; private set; }
    public Guid? AssignedToUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }

    private MaintenanceTicket()
    {
        // EF Core materialization constructor.
    }

    public static MaintenanceTicket Create(
        Guid tenantId, Guid propertyId, string area, string description, MaintenanceTicketPriority priority,
        Guid? roomId = null, bool makesRoomUnusable = false)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException("Ticket description is required.", nameof(description));
        }

        if (makesRoomUnusable && roomId is null)
        {
            throw new ArgumentException("A room-unusable ticket must reference a room.", nameof(roomId));
        }

        return new MaintenanceTicket
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            RoomId = roomId,
            Area = area,
            Description = description.Trim(),
            Priority = priority,
            Status = MaintenanceTicketStatus.Open,
            MakesRoomUnusable = makesRoomUnusable,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void Assign(Guid userId)
    {
        if (Status is MaintenanceTicketStatus.Resolved or MaintenanceTicketStatus.Cancelled)
        {
            throw new DomainException($"Cannot assign a ticket in '{Status}' status.");
        }

        AssignedToUserId = userId;
        Status = MaintenanceTicketStatus.InProgress;
    }

    public void Resolve()
    {
        if (Status is MaintenanceTicketStatus.Resolved or MaintenanceTicketStatus.Cancelled)
        {
            throw new DomainException($"Cannot resolve a ticket in '{Status}' status.");
        }

        Status = MaintenanceTicketStatus.Resolved;
        ResolvedAtUtc = DateTime.UtcNow;
    }

    public void Cancel()
    {
        if (Status is MaintenanceTicketStatus.Resolved or MaintenanceTicketStatus.Cancelled)
        {
            throw new DomainException($"Cannot cancel a ticket in '{Status}' status.");
        }

        Status = MaintenanceTicketStatus.Cancelled;
    }
}
