using StaySphere.Domain.Common;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// The availability ledger — see docs/adr/0001. One row per (PropertyId, RoomTypeId, Date).
/// <see cref="Allotment"/> is physical room count minus rooms currently out of order, plus a
/// deliberate overbooking buffer the property manager sets; <see cref="Sold"/> is rooms committed
/// for that night across all non-cancelled reservations.
///
/// The domain methods below are used by unit tests and by in-process invariant checks; the actual
/// concurrency-safe sale/release on the hot path is a raw ExecuteUpdateAsync in
/// InventoryService — see that class for why a tracked SaveChangesAsync isn't used there.
/// </summary>
public class RoomTypeInventory : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid RoomTypeId { get; private set; }
    public DateOnly Date { get; private set; }
    public int Allotment { get; private set; }
    public int Sold { get; private set; }

    private RoomTypeInventory()
    {
        // EF Core materialization constructor.
    }

    public static RoomTypeInventory Create(Guid tenantId, Guid propertyId, Guid roomTypeId, DateOnly date, int allotment)
    {
        if (allotment < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(allotment), "Allotment cannot be negative.");
        }

        return new RoomTypeInventory
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            RoomTypeId = roomTypeId,
            Date = date,
            Allotment = allotment,
            Sold = 0
        };
    }

    public int Available => Allotment - Sold;

    /// <summary>In-memory invariant check mirroring the DB CHECK constraint — used by unit tests only.</summary>
    public void Sell(int rooms)
    {
        if (rooms <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rooms));
        }

        if (Sold + rooms > Allotment)
        {
            throw new DomainException("Not enough inventory available for this date.");
        }

        Sold += rooms;
    }

    public void Release(int rooms)
    {
        if (rooms <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rooms));
        }

        if (Sold - rooms < 0)
        {
            throw new DomainException("Cannot release more rooms than are sold.");
        }

        Sold -= rooms;
    }

    /// <summary>
    /// Called when a room is taken out of order or returned to service — adjusts capacity without
    /// touching Sold. Allowed to make Allotment temporarily less than Sold (an already-sold room
    /// that then breaks) — that is a legitimate overbooked state the front desk must resolve
    /// manually, not a state the domain should refuse to represent.
    /// </summary>
    public void AdjustAllotment(int delta)
    {
        var next = Allotment + delta;
        if (next < 0)
        {
            throw new DomainException("Allotment cannot go negative.");
        }

        Allotment = next;
    }
}
