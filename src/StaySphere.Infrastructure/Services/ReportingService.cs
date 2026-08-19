using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// Occupancy comes from the same RoomTypeInventory ledger the booking flow writes (Allotment,
/// Sold); revenue comes from ReservationNight's locked-in PriceSnapshot. Both exclude Cancelled
/// reservations only — matching CancelAsync's own inventory-release rule — so a room-nights-sold
/// count here always agrees with what the ledger itself would report for the same range. `to` is
/// exclusive, matching CheckOutDate's convention throughout the booking flow.
/// </summary>
public class ReportingService(StaySphereDbContext db) : IReportingService
{
    public async Task<OccupancyReportDto> GetOccupancySummaryAsync(Guid propertyId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var property = await db.Properties.AsNoTracking().FirstAsync(p => p.Id == propertyId, ct);

        var inventoryTotals = await db.RoomTypeInventories.AsNoTracking()
            .Where(i => i.PropertyId == propertyId && i.Date >= from && i.Date < to)
            .Select(i => new { i.Allotment, i.Sold })
            .ToListAsync(ct);

        var available = inventoryTotals.Sum(i => i.Allotment);
        var sold = inventoryTotals.Sum(i => i.Sold);

        var revenue = await db.ReservationNights.AsNoTracking()
            .Where(n => n.Date >= from && n.Date < to)
            .Join(db.Reservations, n => n.ReservationId, r => r.Id, (n, r) => new { n.PriceSnapshot, r.PropertyId, r.Status })
            .Where(x => x.PropertyId == propertyId && x.Status != ReservationStatus.Cancelled)
            .SumAsync(x => x.PriceSnapshot.Amount, ct);

        var occupancyPercent = available > 0 ? Math.Round(100m * sold / available, 1) : 0m;
        var adr = sold > 0 ? Math.Round(revenue / sold, 2) : 0m;
        var revPar = available > 0 ? Math.Round(revenue / available, 2) : 0m;

        return new OccupancyReportDto(from, to, available, sold, occupancyPercent, adr, revPar, property.Currency);
    }

    public async IAsyncEnumerable<DailyOccupancyRow> StreamDailyOccupancyAsync(
        Guid propertyId, DateOnly from, DateOnly to, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var inventoryByDate = await db.RoomTypeInventories.AsNoTracking()
            .Where(i => i.PropertyId == propertyId && i.Date >= from && i.Date < to)
            .GroupBy(i => i.Date)
            .Select(g => new { Date = g.Key, Available = g.Sum(i => i.Allotment), Sold = g.Sum(i => i.Sold) })
            .ToDictionaryAsync(x => x.Date, ct);

        var revenueByDate = await db.ReservationNights.AsNoTracking()
            .Where(n => n.Date >= from && n.Date < to)
            .Join(db.Reservations, n => n.ReservationId, r => r.Id, (n, r) => new { n.Date, n.PriceSnapshot, r.PropertyId, r.Status })
            .Where(x => x.PropertyId == propertyId && x.Status != ReservationStatus.Cancelled)
            .GroupBy(x => x.Date)
            .Select(g => new { Date = g.Key, Revenue = g.Sum(x => x.PriceSnapshot.Amount) })
            .ToDictionaryAsync(x => x.Date, x => x.Revenue, ct);

        for (var date = from; date < to; date = date.AddDays(1))
        {
            var inventory = inventoryByDate.GetValueOrDefault(date);
            var available = inventory?.Available ?? 0;
            var sold = inventory?.Sold ?? 0;
            var revenue = revenueByDate.GetValueOrDefault(date);
            var occupancyPercent = available > 0 ? Math.Round(100m * sold / available, 1) : 0m;

            yield return new DailyOccupancyRow(date, available, sold, occupancyPercent, revenue);
        }
    }
}
