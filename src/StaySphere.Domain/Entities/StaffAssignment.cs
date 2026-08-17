using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A staff member's access to one property, with a role. This is the row that actually gets
/// checked by resource-based authorization — a role claim on the JWT is never sufficient on its
/// own, per docs/adr/0002. One user can hold separate assignments (with separate roles) at
/// multiple properties in the same tenant.
/// </summary>
public class StaffAssignment : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid UserId { get; private set; }
    public StaffRole Role { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private StaffAssignment()
    {
        // EF Core materialization constructor.
    }

    public static StaffAssignment Create(Guid tenantId, Guid propertyId, Guid userId, StaffRole role) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        PropertyId = propertyId,
        UserId = userId,
        Role = role,
        CreatedAtUtc = DateTime.UtcNow
    };
}
