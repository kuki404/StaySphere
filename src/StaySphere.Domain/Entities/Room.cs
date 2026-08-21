using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

public class Room : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid RoomTypeId { get; private set; }
    public string Number { get; private set; } = string.Empty;
    public int Floor { get; private set; }
    public HousekeepingStatus HousekeepingStatus { get; private set; }
    public bool IsOutOfOrder { get; private set; }
    public string? OutOfOrderReason { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Room()
    {
        // EF Core materialization constructor.
    }

    public static Room Create(Guid tenantId, Guid propertyId, Guid roomTypeId, string number, int floor)
    {
        if (string.IsNullOrWhiteSpace(number))
        {
            throw new ArgumentException("Room number is required.", nameof(number));
        }

        return new Room
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            RoomTypeId = roomTypeId,
            Number = number.Trim(),
            Floor = floor,
            HousekeepingStatus = HousekeepingStatus.Dirty,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Housekeeping state machine: Dirty -> Cleaning -> Clean -> Inspected, plus two explicit
    /// resets back to Dirty — from Inspected (a new guest checked into/used the room after it was
    /// signed off, or the previous sign-off is being redone) and from Cleaning (the clean was
    /// abandoned partway through). Without a reset, a room that reaches Inspected could never be
    /// worked on again outside an actual checkout (<see cref="MarkDirtyAfterCheckout"/>) — every
    /// other transition remains forward-only and rejected.
    /// </summary>
    public void AdvanceHousekeeping(HousekeepingStatus next)
    {
        var isValidStep = (HousekeepingStatus, next) switch
        {
            (HousekeepingStatus.Dirty, HousekeepingStatus.Cleaning) => true,
            (HousekeepingStatus.Cleaning, HousekeepingStatus.Clean) => true,
            (HousekeepingStatus.Clean, HousekeepingStatus.Inspected) => true,
            (HousekeepingStatus.Inspected, HousekeepingStatus.Dirty) => true,
            (HousekeepingStatus.Cleaning, HousekeepingStatus.Dirty) => true,
            _ => false
        };

        if (!isValidStep)
        {
            throw new DomainException($"Cannot move housekeeping status from '{HousekeepingStatus}' to '{next}'.");
        }

        HousekeepingStatus = next;
    }

    public void MarkDirtyAfterCheckout() => HousekeepingStatus = HousekeepingStatus.Dirty;

    /// <summary>
    /// Taking a room out of order (or returning it to service) must also adjust
    /// RoomTypeInventory.Allotment for the affected dates — that write happens in
    /// MaintenanceService, in the same transaction as this flag flip. See docs/adr/0001.
    /// </summary>
    public void SetOutOfOrder(bool isOutOfOrder, string? reason = null)
    {
        if (isOutOfOrder && string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("A reason is required to take a room out of order.");
        }

        IsOutOfOrder = isOutOfOrder;
        OutOfOrderReason = isOutOfOrder ? reason : null;
    }
}
