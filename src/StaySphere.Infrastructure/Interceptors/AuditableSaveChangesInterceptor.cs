using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;

namespace StaySphere.Infrastructure.Interceptors;

/// <summary>
/// Three jobs on every SaveChanges, in this order (soft-delete rewrite must run before the
/// audit-stamp pass, so a rewritten Deleted-&gt;Modified entity still gets its UpdatedAtUtc stamped):
///
/// 1. Rewrite a tracked delete of an ISoftDeletable entity into a flag-set update.
/// 2. Stamp IAuditable's Created/Updated fields.
/// 3. Append an AuditEntry row for entities whose changes matter for a financial/compliance
///    trail (Payment, Reservation, MaintenanceTicket) — a plain CreatedAtUtc only ever shows the
///    latest state; this is the append-only history ShopSphere's siblings don't have.
///
/// Registered as a singleton (see Program.cs) so it can be baked into the pooled/scoped DbContext
/// options rather than resolved fresh per SaveChanges call.
/// </summary>
public class AuditableSaveChangesInterceptor(IHttpContextAccessor httpContextAccessor) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var currentUser = httpContextAccessor.HttpContext?.User?.Identity?.Name;
        var now = DateTime.UtcNow;
        var auditEntries = new List<AuditEntry>();

        foreach (var entry in context.ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAtUtc = now;
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAtUtc = now;
                    entry.Entity.CreatedBy = currentUser;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAtUtc = now;
                    entry.Entity.UpdatedBy = currentUser;
                    break;
            }
        }

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            (string EntityType, Guid EntityId, Guid TenantId, string Action, string Details)? record = entry.Entity switch
            {
                Payment payment when entry.State == EntityState.Added =>
                    (nameof(Payment), payment.Id, payment.TenantId, "Created", $"{payment.Amount} via {payment.Method}"),
                Payment payment when entry.State == EntityState.Modified =>
                    (nameof(Payment), payment.Id, payment.TenantId, "StatusChanged", payment.Status.ToString()),
                Reservation reservation when entry.State == EntityState.Modified =>
                    (nameof(Reservation), reservation.Id, reservation.TenantId, "StatusChanged", reservation.Status.ToString()),
                MaintenanceTicket ticket when entry.State == EntityState.Modified =>
                    (nameof(MaintenanceTicket), ticket.Id, ticket.TenantId, "StatusChanged", ticket.Status.ToString()),
                _ => null
            };

            if (record is { } value)
            {
                auditEntries.Add(AuditEntry.Record(value.TenantId, value.EntityType, value.EntityId, value.Action, currentUser, value.Details));
            }
        }

        if (auditEntries.Count > 0)
        {
            context.Set<AuditEntry>().AddRange(auditEntries);
        }
    }
}
