using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>
/// Append-only audit trail for money and status-changing events — deliberately separate from
/// IAuditable's CreatedAtUtc/UpdatedAtUtc (which only ever show the *latest* state). Written by
/// AuditableSaveChangesInterceptor (Infrastructure) whenever a tracked entity that opts in
/// (payments, reservation status, folio charges) is inserted or modified. Rows are never updated
/// or deleted once written.
/// </summary>
public class AuditEntry : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string EntityType { get; private set; } = string.Empty;
    public Guid EntityId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string? Details { get; private set; }
    public string? PerformedBy { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private AuditEntry()
    {
        // EF Core materialization constructor.
    }

    public static AuditEntry Record(
        Guid tenantId, string entityType, Guid entityId, string action, string? performedBy, string? details = null) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        EntityType = entityType,
        EntityId = entityId,
        Action = action,
        Details = details,
        PerformedBy = performedBy,
        OccurredAtUtc = DateTime.UtcNow
    };
}
