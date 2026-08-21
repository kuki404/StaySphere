using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// The classic PMS nightly sweep: posts tonight's room charge to every open folio, flags no-shows,
/// and rolls the property's business date forward — all in one SaveChangesAsync so it commits or
/// fails as a single unit. Idempotency comes from NightAuditRun's unique (PropertyId, BusinessDate)
/// index: the pre-check below short-circuits the common case cheaply, and the unique-index
/// violation catch is the actual concurrency-safe guard against two overlapping runs.
/// </summary>
public class NightAuditService(StaySphereDbContext db) : INightAuditService
{
    public async Task<Result<NightAuditResultDto>> RunForPropertyAsync(Guid propertyId, CancellationToken ct = default)
    {
        // IgnoreQueryFilters throughout: this method runs both behind the authenticated endpoint
        // (which already checks IsAuthorizedForPropertyAsync for propertyId before calling in —
        // that authorization, not the ambient tenant query filter, is the real boundary here) and
        // from NightAuditBackgroundService's unattended sweep, which has no HttpContext and so no
        // tenant claim for the filter to match — without this, every query below would silently
        // return nothing and the sweep would never do anything.
        var property = await db.Properties.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == propertyId, ct);
        if (property is null)
        {
            return Result<NightAuditResultDto>.Failure("Property not found.", ResultErrorType.NotFound);
        }

        var businessDate = property.CurrentBusinessDate;

        var alreadyRun = await db.NightAuditRuns.AsNoTracking()
            .AnyAsync(r => r.PropertyId == propertyId && r.BusinessDate == businessDate, ct);
        if (alreadyRun)
        {
            return Result<NightAuditResultDto>.Success(new NightAuditResultDto(propertyId, businessDate, 0, 0, AlreadyRun: true));
        }

        // No-shows: Confirmed reservations whose stay was supposed to start today and never
        // checked in by the time the audit runs.
        var noShowCandidates = await db.Reservations.IgnoreQueryFilters()
            .Where(r => r.PropertyId == propertyId && r.Status == ReservationStatus.Confirmed && r.CheckInDate == businessDate)
            .ToListAsync(ct);

        foreach (var reservation in noShowCandidates)
        {
            reservation.MarkNoShow();
        }

        // Room charges: every currently-checked-in reservation that has a night dated tonight
        // gets that night's locked-in price (from Phase 5's price-snapshot) posted to its folio.
        var checkedInReservationIds = await db.Reservations.IgnoreQueryFilters()
            .Where(r => r.PropertyId == propertyId && r.Status == ReservationStatus.CheckedIn)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var roomChargesPosted = 0;
        if (checkedInReservationIds.Count > 0)
        {
            var nightsForTonight = await db.ReservationNights
                .Where(n => checkedInReservationIds.Contains(n.ReservationId) && n.Date == businessDate)
                .ToListAsync(ct);

            if (nightsForTonight.Count > 0)
            {
                var reservationIdsWithNightTonight = nightsForTonight.Select(n => n.ReservationId).ToList();
                var openFolios = await db.Folios.IgnoreQueryFilters()
                    .Where(f => reservationIdsWithNightTonight.Contains(f.ReservationId) && !f.IsClosed)
                    .ToListAsync(ct);
                var folioByReservationId = openFolios.ToDictionary(f => f.ReservationId);

                foreach (var night in nightsForTonight)
                {
                    // A checked-in reservation should always have an open folio (opened in the
                    // same call that transitioned it to CheckedIn) — skip rather than crash the
                    // whole property's sweep if that invariant is ever violated by a bug elsewhere.
                    if (!folioByReservationId.TryGetValue(night.ReservationId, out var folio))
                    {
                        continue;
                    }

                    var charge = FolioCharge.Create(
                        folio.Id, FolioChargeType.RoomNight, $"Room charge — {businessDate:yyyy-MM-dd}", night.PriceSnapshot);
                    folio.AddCharge(charge);
                    db.FolioCharges.Add(charge);
                    roomChargesPosted++;
                }
            }
        }

        property.AdvanceBusinessDate();
        db.NightAuditRuns.Add(NightAuditRun.Create(property.TenantId, propertyId, businessDate, roomChargesPosted, noShowCandidates.Count));

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent run for the same property won the race and committed its
            // NightAuditRun row first — the unique index rejected this one. Every change tracked
            // above (no-shows, charges, business-date advance) was part of the same SaveChanges
            // call, so none of it was partially applied.
            return Result<NightAuditResultDto>.Success(new NightAuditResultDto(propertyId, businessDate, 0, 0, AlreadyRun: true));
        }

        return Result<NightAuditResultDto>.Success(
            new NightAuditResultDto(propertyId, businessDate, roomChargesPosted, noShowCandidates.Count, AlreadyRun: false));
    }
}
