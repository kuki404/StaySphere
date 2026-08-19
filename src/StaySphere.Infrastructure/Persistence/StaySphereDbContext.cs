using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Abstractions;
using StaySphere.Domain.Entities;
using StaySphere.Infrastructure.Identity;

namespace StaySphere.Infrastructure.Persistence;

/// <summary>
/// Every tenant-scoped entity gets a global query filter comparing its denormalized TenantId
/// against ICurrentTenantProvider.TenantId (resolved from the JWT's tenant_id claim — see
/// Multitenancy/CurrentTenantProvider and docs/adr/0002). A null TenantId (no authenticated
/// request, e.g. a background job running outside a request) matches nothing, not everything.
///
/// This context takes a SCOPED ICurrentTenantProvider, which is why it's registered with plain
/// AddDbContext, not AddDbContextPool — pooling a context whose constructor depends on a
/// request-scoped service fails DI callsite validation at startup. See Program.cs for the
/// registration and the same trade-off TaskFlow already made.
/// </summary>
public class StaySphereDbContext(DbContextOptions<StaySphereDbContext> options, ICurrentTenantProvider tenantProvider)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<StaffAssignment> StaffAssignments => Set<StaffAssignment>();

    public DbSet<RoomType> RoomTypes => Set<RoomType>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RatePlan> RatePlans => Set<RatePlan>();
    public DbSet<RoomTypeInventory> RoomTypeInventories => Set<RoomTypeInventory>();
    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationNight> ReservationNights => Set<ReservationNight>();
    public DbSet<RoomAssignment> RoomAssignments => Set<RoomAssignment>();

    public DbSet<HousekeepingTask> HousekeepingTasks => Set<HousekeepingTask>();
    public DbSet<MaintenanceTicket> MaintenanceTickets => Set<MaintenanceTicket>();

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();

    public DbSet<Folio> Folios => Set<Folio>();
    public DbSet<FolioCharge> FolioCharges => Set<FolioCharge>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<NightAuditRun> NightAuditRuns => Set<NightAuditRun>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(StaySphereDbContext).Assembly);

        // --- Tenant isolation (docs/adr/0002) ---
        builder.Entity<Property>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<StaffAssignment>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<RoomType>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId && !e.IsDeleted);
        builder.Entity<Room>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<RatePlan>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId && !e.IsDeleted);
        builder.Entity<RoomTypeInventory>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<Guest>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<Reservation>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<HousekeepingTask>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<MaintenanceTicket>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<Employee>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId && !e.IsDeleted);
        builder.Entity<Shift>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<TimeEntry>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<Folio>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<Payment>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);
        builder.Entity<AuditEntry>().HasQueryFilter(e => e.TenantId == tenantProvider.TenantId);

        // ReservationNight, RoomAssignment and FolioCharge carry no TenantId of their own — they
        // are always reached through their tenant-filtered parent (Reservation / Folio), so a
        // second filter on the child would be redundant, not an isolation gap.

        // Identity's own Users set is NOT filtered by tenant: anywhere staff are looked up by
        // email across tenants (e.g. inviting a user who doesn't exist yet), the tenant must be
        // re-checked by hand, exactly as TaskFlow's AddMemberAsync does.
    }
}
