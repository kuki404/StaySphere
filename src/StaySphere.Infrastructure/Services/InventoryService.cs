using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Exceptions;
using StaySphere.Infrastructure.Caching;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// The manual escape hatch for the seed/nightly ledger only ever reaching ~60 days out — without
/// this, a room type is silently sold out for good on day 61. New rows get an allotment equal to
/// the room type's current in-service (not-out-of-order) room count; existing rows in the range
/// are left alone unless Delta is non-zero, in which case AdjustAllotment (previously dead code)
/// is the actual write for both existing and freshly-created rows.
/// </summary>
public class InventoryService(StaySphereDbContext db, AvailabilityCache availabilityCache) : IInventoryService
{
    public async Task<Result<AdjustAllotmentResultDto>> AdjustAllotmentAsync(AdjustAllotmentRequest request, CancellationToken ct = default)
    {
        var roomType = await db.RoomTypes.AsNoTracking()
            .FirstOrDefaultAsync(rt => rt.Id == request.RoomTypeId && rt.PropertyId == request.PropertyId, ct);
        if (roomType is null)
        {
            return Result<AdjustAllotmentResultDto>.Failure("Room type not found for this property.", ResultErrorType.NotFound);
        }

        var dates = Enumerable.Range(0, request.ToDate.DayNumber - request.FromDate.DayNumber + 1)
            .Select(offset => request.FromDate.AddDays(offset))
            .ToList();

        var existingRows = await db.RoomTypeInventories
            .Where(i => i.PropertyId == request.PropertyId && i.RoomTypeId == request.RoomTypeId && dates.Contains(i.Date))
            .ToDictionaryAsync(i => i.Date, ct);

        var defaultAllotment = await db.Rooms.CountAsync(
            r => r.PropertyId == request.PropertyId && r.RoomTypeId == request.RoomTypeId && !r.IsOutOfOrder, ct);

        var created = 0;
        var adjusted = 0;

        foreach (var date in dates)
        {
            if (existingRows.TryGetValue(date, out var row))
            {
                if (request.Delta == 0)
                {
                    continue;
                }

                try
                {
                    row.AdjustAllotment(request.Delta);
                }
                catch (DomainException ex)
                {
                    return Result<AdjustAllotmentResultDto>.Failure(ex.Message, ResultErrorType.Conflict);
                }

                adjusted++;
            }
            else
            {
                var allotment = Math.Max(0, defaultAllotment + request.Delta);
                db.RoomTypeInventories.Add(RoomTypeInventory.Create(roomType.TenantId, request.PropertyId, request.RoomTypeId, date, allotment));
                created++;
            }
        }

        await db.SaveChangesAsync(ct);
        await availabilityCache.InvalidateAsync(request.PropertyId, ct);

        return Result<AdjustAllotmentResultDto>.Success(new AdjustAllotmentResultDto(created, adjusted));
    }
}
