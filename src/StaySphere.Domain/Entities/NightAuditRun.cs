using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>
/// One row per (Property, BusinessDate) that ever completed a night audit. The unique index on
/// that pair (see NightAuditRunConfiguration) is what makes the audit idempotent per business
/// date — a retry or a second replica racing to run the same night's audit hits the constraint on
/// insert and backs off, rather than double-posting every open folio's room charge.
/// </summary>
public class NightAuditRun : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public DateOnly BusinessDate { get; private set; }
    public int RoomChargesPosted { get; private set; }
    public int NoShowsFlagged { get; private set; }
    public DateTime CompletedAtUtc { get; private set; }

    private NightAuditRun()
    {
        // EF Core materialization constructor.
    }

    public static NightAuditRun Create(Guid tenantId, Guid propertyId, DateOnly businessDate, int roomChargesPosted, int noShowsFlagged) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        PropertyId = propertyId,
        BusinessDate = businessDate,
        RoomChargesPosted = roomChargesPosted,
        NoShowsFlagged = noShowsFlagged,
        CompletedAtUtc = DateTime.UtcNow
    };
}
