using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Exceptions;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// Guest is tenant-scoped, not property-scoped (see Domain/Entities/Guest.cs) — the global tenant
/// query filter is what actually isolates one hotel group's guests from another's here, so every
/// query below is a plain tenant-filtered query with no explicit PropertyId predicate; PropertyId
/// only shows up at the endpoint layer, for the StaffRole authorization check.
/// </summary>
public class GuestService(StaySphereDbContext db) : IGuestService
{
    public async Task<PagedResult<GuestSummaryDto>> SearchAsync(string? search, int page, int pageSize, CancellationToken ct = default)
    {
        var query = db.Guests.AsNoTracking().Where(g => !g.IsAnonymized);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(g =>
                g.FirstName.Contains(term) || g.LastName.Contains(term) || g.Email.Contains(term)
                || (g.Phone != null && g.Phone.Contains(term)));
        }

        var paging = new PagedRequest(page, pageSize);
        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(g => g.LastName).ThenBy(g => g.FirstName)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(g => new GuestSummaryDto(
                g.Id, g.FirstName + " " + g.LastName, g.Email, g.Phone,
                db.Reservations.Count(r => r.GuestId == g.Id)))
            .ToListAsync(ct);

        return new PagedResult<GuestSummaryDto>(items, totalCount, paging.Page, paging.PageSize);
    }

    public async Task<Result<GuestProfileDto>> GetProfileAsync(Guid guestId, CancellationToken ct = default)
    {
        var guest = await db.Guests.AsNoTracking().FirstOrDefaultAsync(g => g.Id == guestId, ct);
        if (guest is null)
        {
            return Result<GuestProfileDto>.Failure("Guest not found.", ResultErrorType.NotFound);
        }

        var reservations = await db.Reservations.AsNoTracking()
            .Where(r => r.GuestId == guestId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new ReservationSummaryDto(
                r.Id, r.ConfirmationCode, guest.FirstName + " " + guest.LastName, r.CheckInDate, r.CheckOutDate, r.RoomCount, r.Status.ToString()))
            .ToListAsync(ct);

        return Result<GuestProfileDto>.Success(ToProfileDto(guest, reservations));
    }

    public async Task<Result<GuestProfileDto>> UpdateContactInfoAsync(Guid guestId, string? phone, string? notes, CancellationToken ct = default)
    {
        var guest = await db.Guests.FirstOrDefaultAsync(g => g.Id == guestId, ct);
        if (guest is null)
        {
            return Result<GuestProfileDto>.Failure("Guest not found.", ResultErrorType.NotFound);
        }

        try
        {
            guest.UpdateContactInfo(phone, notes);
        }
        catch (DomainException ex)
        {
            return Result<GuestProfileDto>.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);

        var reservations = await db.Reservations.AsNoTracking()
            .Where(r => r.GuestId == guestId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new ReservationSummaryDto(
                r.Id, r.ConfirmationCode, guest.FirstName + " " + guest.LastName, r.CheckInDate, r.CheckOutDate, r.RoomCount, r.Status.ToString()))
            .ToListAsync(ct);

        return Result<GuestProfileDto>.Success(ToProfileDto(guest, reservations));
    }

    private static GuestProfileDto ToProfileDto(Domain.Entities.Guest guest, IReadOnlyList<ReservationSummaryDto> reservations) => new(
        guest.Id, guest.FirstName, guest.LastName, guest.Email, guest.Phone, guest.Notes, guest.IsAnonymized, reservations);
}
