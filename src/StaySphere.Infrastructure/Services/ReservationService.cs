using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Infrastructure.Caching;
using StaySphere.Infrastructure.Observability;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

/// <summary>
/// The flagship implementation — see docs/adr/0001. CreateAsync's inventory sale is one
/// conditional set-based ExecuteUpdateAsync per night, inside a transaction wrapped in the
/// execution strategy (required because EnableRetryOnFailure means a manual transaction must go
/// through the strategy so a transient-fault retry replays the whole unit — ShopSphere's checkout
/// documents the same requirement). If the affected row count is less than the number of nights
/// requested, the range was not fully available for every night and the whole transaction rolls
/// back — no partial booking, no read-then-write gap for two concurrent requests to race through.
/// </summary>
public class ReservationService(
    StaySphereDbContext db, AvailabilityCache availabilityCache, ILogger<ReservationService> logger) : IReservationService
{
    public async Task<Result<ReservationDto>> CreateAsync(CreateReservationRequest request, CancellationToken ct = default)
    {
        using var activity = ActivitySources.Reservations.StartActivity("reservations.create");
        activity?.SetTag("property.id", request.PropertyId);
        activity?.SetTag("room_type.id", request.RoomTypeId);
        activity?.SetTag("room_count", request.RoomCount);

        var roomType = await db.RoomTypes.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.RoomTypeId && r.PropertyId == request.PropertyId, ct);
        if (roomType is null)
        {
            return Result<ReservationDto>.Failure("Room type not found for this property.", ResultErrorType.NotFound);
        }

        var ratePlan = await db.RatePlans.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.RatePlanId && r.RoomTypeId == request.RoomTypeId, ct);
        if (ratePlan is null)
        {
            return Result<ReservationDto>.Failure("Rate plan not found for this room type.", ResultErrorType.NotFound);
        }

        var nights = Enumerable.Range(0, request.CheckOutDate.DayNumber - request.CheckInDate.DayNumber)
            .Select(offset => request.CheckInDate.AddDays(offset))
            .ToList();

        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            // The conditional set-based update the database itself arbitrates — see docs/adr/0001.
            // Every price-server-computed rule in the Security table starts here: the client never
            // supplies a price or an availability decision, only dates and a room count.
            var soldRows = await db.RoomTypeInventories
                .Where(i => i.PropertyId == request.PropertyId
                            && i.RoomTypeId == request.RoomTypeId
                            && nights.Contains(i.Date)
                            && i.Sold + request.RoomCount <= i.Allotment)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Sold, i => i.Sold + request.RoomCount), ct);

            if (soldRows != nights.Count)
            {
                await transaction.RollbackAsync(ct);
                logger.ReservationRejectedNotAvailable(request.PropertyId, request.RoomTypeId);
                activity?.SetTag("outcome", "not_available");
                return Result<ReservationDto>.Failure(
                    "The requested room type is not available for every night of this stay.", ResultErrorType.Conflict);
            }

            var guest = await db.Guests.FirstOrDefaultAsync(
                g => g.TenantId == roomType.TenantId && g.Email == request.GuestEmail.ToLowerInvariant(), ct);
            if (guest is null)
            {
                guest = Guest.Create(roomType.TenantId, request.GuestFirstName, request.GuestLastName, request.GuestEmail);
                db.Guests.Add(guest);
            }

            var reservation = Reservation.Create(
                roomType.TenantId, request.PropertyId, guest.Id, request.RoomTypeId, request.RatePlanId,
                request.CheckInDate, request.CheckOutDate, request.RoomCount);
            db.Reservations.Add(reservation);

            // Price locked in now — a later rate change must never rewrite this reservation's bill.
            var pricePerNight = ratePlan.PriceFor(roomType.BaseRate);
            foreach (var night in nights)
            {
                db.ReservationNights.Add(ReservationNight.Create(reservation.Id, night, pricePerNight));
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            await availabilityCache.InvalidateAsync(request.PropertyId, ct);

            logger.ReservationCreated(reservation.Id, request.PropertyId, request.RoomTypeId, nights.Count);
            activity?.SetTag("outcome", "created");
            activity?.SetTag("reservation.id", reservation.Id);

            var dto = new ReservationDto(
                reservation.Id, reservation.ConfirmationCode, reservation.PropertyId, reservation.RoomTypeId,
                guest.Id, guest.FullName, reservation.CheckInDate, reservation.CheckOutDate, reservation.RoomCount,
                reservation.Status.ToString(),
                nights.Select(n => new ReservationNightDto(n, pricePerNight.Amount, pricePerNight.Currency)).ToList());

            return Result<ReservationDto>.Success(dto);
        });
    }

    public async Task<IReadOnlyList<RoomTypeAvailabilityDto>> GetAvailabilityAsync(AvailabilityQuery query, CancellationToken ct = default) =>
        await availabilityCache.GetOrCreateAsync(query.PropertyId, query.CheckInDate, query.CheckOutDate, async token =>
        {
            var nights = query.CheckOutDate.DayNumber - query.CheckInDate.DayNumber;

            // MinAvailable across every night in the range — a room type is only genuinely
            // available for the whole stay if every night in it has room left, not just the first.
            var results = await db.RoomTypeInventories
                .Where(i => i.PropertyId == query.PropertyId && i.Date >= query.CheckInDate && i.Date < query.CheckOutDate)
                .GroupBy(i => i.RoomTypeId)
                .Where(g => g.Count() == nights)
                .Select(g => new { RoomTypeId = g.Key, MinAvailable = g.Min(i => i.Allotment - i.Sold) })
                .Join(db.RoomTypes, a => a.RoomTypeId, rt => rt.Id, (a, rt) => new { a.RoomTypeId, a.MinAvailable, rt.Name, rt.BaseRate })
                .ToListAsync(token);

            return (IReadOnlyList<RoomTypeAvailabilityDto>)results
                .Select(r => new RoomTypeAvailabilityDto(r.RoomTypeId, r.Name, r.MinAvailable, r.BaseRate.Amount, r.BaseRate.Currency))
                .ToList();
        }, ct);

    public async Task<Result<ReservationDto>> GetByIdAsync(Guid reservationId, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        if (reservation is null)
        {
            return Result<ReservationDto>.Failure("Reservation not found.", ResultErrorType.NotFound);
        }

        var guest = await db.Guests.AsNoTracking().FirstAsync(g => g.Id == reservation.GuestId, ct);
        var nights = await db.ReservationNights.AsNoTracking()
            .Where(n => n.ReservationId == reservationId)
            .OrderBy(n => n.Date)
            .Select(n => new ReservationNightDto(n.Date, n.PriceSnapshot.Amount, n.PriceSnapshot.Currency))
            .ToListAsync(ct);

        var dto = new ReservationDto(
            reservation.Id, reservation.ConfirmationCode, reservation.PropertyId, reservation.RoomTypeId,
            guest.Id, guest.FullName, reservation.CheckInDate, reservation.CheckOutDate, reservation.RoomCount,
            reservation.Status.ToString(), nights);

        return Result<ReservationDto>.Success(dto);
    }

    public async Task<Result> ConfirmAsync(Guid reservationId, CancellationToken ct = default) =>
        await ApplyTransitionAsync(reservationId, r => r.Confirm(), ct);

    public async Task<Result> CheckInAsync(Guid reservationId, CancellationToken ct = default)
    {
        var result = await ApplyTransitionAsync(reservationId, r => r.CheckIn(), ct);
        if (!result.Succeeded)
        {
            return result;
        }

        // "Opened at check-in" per the plan's domain model — a folio must exist before any charge
        // (including the night audit's nightly room charge) can be posted against this stay.
        var alreadyHasFolio = await db.Folios.AsNoTracking().AnyAsync(f => f.ReservationId == reservationId, ct);
        if (!alreadyHasFolio)
        {
            var reservation = await db.Reservations.AsNoTracking().FirstAsync(r => r.Id == reservationId, ct);
            var property = await db.Properties.AsNoTracking().FirstAsync(p => p.Id == reservation.PropertyId, ct);
            db.Folios.Add(Folio.Open(reservation.TenantId, reservationId, property.Currency));
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    public async Task<Result> CheckOutAsync(Guid reservationId, CancellationToken ct = default)
    {
        var result = await ApplyTransitionAsync(reservationId, r => r.CheckOut(), ct);
        if (!result.Succeeded)
        {
            return result;
        }

        // Closed at check-out regardless of balance — a hotel commonly checks a guest out with a
        // balance still due (invoiced later), rather than blocking checkout on payment.
        var folio = await db.Folios.FirstOrDefaultAsync(f => f.ReservationId == reservationId, ct);
        if (folio is not null && !folio.IsClosed)
        {
            folio.Close();
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    public async Task<Result> CancelAsync(Guid reservationId, CancellationToken ct = default)
    {
        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct);
            if (reservation is null)
            {
                await transaction.RollbackAsync(ct);
                return Result.Failure("Reservation not found.", ResultErrorType.NotFound);
            }

            try
            {
                reservation.Cancel();
            }
            catch (Domain.Exceptions.DomainException ex)
            {
                await transaction.RollbackAsync(ct);
                return Result.Failure(ex.Message, ResultErrorType.Conflict);
            }

            var nights = await db.ReservationNights.Where(n => n.ReservationId == reservationId).Select(n => n.Date).ToListAsync(ct);

            // Guarded by the same conditional-update shape as the sale: Sold - RoomCount can never
            // go below 0 for a row, so a double-cancel (or a race with another cancel) can't
            // under-count Sold — the WHERE clause on Sold itself is the guard, not application logic.
            await db.RoomTypeInventories
                .Where(i => i.PropertyId == reservation.PropertyId && i.RoomTypeId == reservation.RoomTypeId
                            && nights.Contains(i.Date) && i.Sold >= reservation.RoomCount)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Sold, i => i.Sold - reservation.RoomCount), ct);

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            await availabilityCache.InvalidateAsync(reservation.PropertyId, ct);

            return Result.Success();
        });
    }

    private async Task<Result> ApplyTransitionAsync(Guid reservationId, Action<Reservation> transition, CancellationToken ct)
    {
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        if (reservation is null)
        {
            return Result.Failure("Reservation not found.", ResultErrorType.NotFound);
        }

        try
        {
            transition(reservation);
        }
        catch (Domain.Exceptions.DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure("This reservation was modified by someone else. Reload and try again.", ResultErrorType.Conflict);
        }

        return Result.Success();
    }
}
