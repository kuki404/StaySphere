namespace StaySphere.Domain.Common;

/// <summary>
/// Marks an entity as tenant-scoped. <see cref="TenantId"/> is denormalized onto every
/// tenant-scoped table (not just <c>Property</c>) so the EF Core global query filter that enforces
/// isolation (see StaySphereDbContext.OnModelCreating) never needs a join up the hierarchy to
/// decide whether a row belongs to the current tenant.
/// </summary>
public interface IHasTenant
{
    Guid TenantId { get; }
}
