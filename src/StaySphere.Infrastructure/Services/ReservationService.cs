using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StaySphere.Application.Abstractions;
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
    StaySphereDbContext db, AvailabilityCache availabilityCache, ICurrentTenantProvider tenantProvider,
    ILogger<ReservationService> logger) : IReservationService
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

    public async Task<IReadOnlyList<RoomTypeAvailabilityDto>> GetAvailabilityAsync(AvailabilityQuery query, CancellationToken ct = default)
    {
        // HybridCache's stampede protection can share one in-flight factory Task across multiple
        // *different* concurrent callers for the same key, so the factory below deliberately runs
        // detached from any one caller's ExecutionContext — which means IHttpContextAccessor (and
        // therefore the scoped ICurrentTenantProvider the DbContext's global query filters read
        // from) sees no HttpContext inside it, and every tenant-filtered EF query silently
        // evaluates to `WHERE 0 = 1`. Reproduced against a real cache/request pipeline, not caught
        // by any unit or integration test that resolves ICurrentTenantProvider a different way — so
        // the tenant id is read HERE, before entering the factory (still inside the real request's
        // context), and threaded in as an explicit filter instead of relying on the ambient one.
        var tenantId = tenantProvider.TenantId
            ?? throw new InvalidOperationException("No tenant_id claim in the current context.");

        return await availabilityCache.GetOrCreateAsync(query.PropertyId, query.CheckInDate, query.CheckOutDate, async token =>
        {
            var nights = query.CheckOutDate.DayNumber - query.CheckInDate.DayNumber;

            // MinAvailable across every night in the range — a room type is only genuinely
            // available for the whole stay if every night in it has room left, not just the first.
            var inventory = await db.RoomTypeInventories.IgnoreQueryFilters()
                .Where(i => i.TenantId == tenantId && i.PropertyId == query.PropertyId
                            && i.Date >= query.CheckInDate && i.Date < query.CheckOutDate)
                .GroupBy(i => i.RoomTypeId)
                .Where(g => g.Count() == nights)
                .Select(g => new { RoomTypeId = g.Key, MinAvailable = g.Min(i => i.Allotment - i.Sold) })
                .Join(db.RoomTypes.IgnoreQueryFilters().Where(rt => rt.TenantId == tenantId && !rt.IsDeleted),
                    a => a.RoomTypeId, rt => rt.Id, (a, rt) => new { a.RoomTypeId, a.MinAvailable, rt.Name, rt.BaseRate })
                .ToListAsync(token);

            // Cheapest active rate plan per room type — a room type with no rate plan at all can't
            // be booked, so it's excluded here rather than returned with a RatePlanId of Guid.Empty.
            var cheapestRatePlanByRoomType = await db.RatePlans.IgnoreQueryFilters()
                .Where(rp => rp.TenantId == tenantId && !rp.IsDeleted && rp.PropertyId == query.PropertyId)
                .GroupBy(rp => rp.RoomTypeId)
                .Select(g => g.OrderBy(rp => rp.PriceModifier).First())
                .ToDictionaryAsync(rp => rp.RoomTypeId, token);

            return (IReadOnlyList<RoomTypeAvailabilityDto>)inventory
                .Where(r => cheapestRatePlanByRoomType.ContainsKey(r.RoomTypeId))
                .Select(r =>
                {
                    var ratePlan = cheapestRatePlanByRoomType[r.RoomTypeId];
                    var price = ratePlan.PriceFor(r.BaseRate);
                    return new RoomTypeAvailabilityDto(r.RoomTypeId, r.Name, ratePlan.Id, r.MinAvailable, price.Amount, price.Currency);
                })
                .ToList();
        }, ct);
    }

    public async Task<FrontDeskSummaryDto> GetFrontDeskSummaryAsync(Guid propertyId, DateOnly businessDate, CancellationToken ct = default)
    {
        var baseQuery = db.Reservations.AsNoTracking()
            .Where(r => r.PropertyId == propertyId)
            .Join(db.Guests, r => r.GuestId, g => g.Id, (r, g) => new { r, g.FullName });

        var arrivals = await baseQuery
            .Where(x => x.r.CheckInDate == businessDate && x.r.Status == Domain.Enums.ReservationStatus.Confirmed)
            .Select(x => new ReservationSummaryDto(x.r.Id, x.r.ConfirmationCode, x.FullName, x.r.CheckInDate, x.r.CheckOutDate, x.r.RoomCount, x.r.Status.ToString()))
            .ToListAsync(ct);

        var inHouse = await baseQuery
            .Where(x => x.r.Status == Domain.Enums.ReservationStatus.CheckedIn)
            .Select(x => new ReservationSummaryDto(x.r.Id, x.r.ConfirmationCode, x.FullName, x.r.CheckInDate, x.r.CheckOutDate, x.r.RoomCount, x.r.Status.ToString()))
            .ToListAsync(ct);

        var departures = inHouse.Where(r => r.CheckOutDate == businessDate).ToList();

        return new FrontDeskSummaryDto(arrivals, inHouse, departures);
    }

    public async Task<PagedResult<ReservationSummaryDto>> ListAsync(ListReservationsQuery query, CancellationToken ct = default)
    {
        var filtered = db.Reservations.AsNoTracking().Where(r => r.PropertyId == query.PropertyId);

        if (!string.IsNullOrWhiteSpace(query.Status) && Enum.TryParse<Domain.Enums.ReservationStatus>(query.Status, out var status))
        {
            filtered = filtered.Where(r => r.Status == status);
        }

        if (query.CheckInFrom is not null)
        {
            filtered = filtered.Where(r => r.CheckInDate >= query.CheckInFrom);
        }

        if (query.CheckInTo is not null)
        {
            filtered = filtered.Where(r => r.CheckInDate <= query.CheckInTo);
        }

        // Ordering before the Guest join, not after: EF Core has repeatedly failed to translate an
        // OrderBy applied to a positional-record projection built from a Join in this codebase
        // (GetShiftsForWeekAsync, GetEmployeesAsync both hit this) — caught only at query-execution
        // time, never by `dotnet build`. Keeping the order-by upstream of every join avoids it.
        var joined = filtered
            .OrderByDescending(r => r.CreatedAtUtc)
            // Guest.FullName is a computed C# property ($"{FirstName} {LastName}"), not a mapped
            // column, so it can't appear inside a translated Where — EF threw
            // InvalidOperationException at query-execution time (not caught by `dotnet build`)
            // the first time this search was actually run. FirstName/LastName are real columns.
            .Join(db.Guests, r => r.GuestId, g => g.Id, (r, g) => new { r, g.FirstName, g.LastName, FullName = g.FirstName + " " + g.LastName });

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            joined = joined.Where(x => x.FirstName.Contains(term) || x.LastName.Contains(term) || x.r.ConfirmationCode.Contains(term));
        }

        var totalCount = await joined.CountAsync(ct);
        var paging = query.ToPagedRequest();

        var items = await joined
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(x => new ReservationSummaryDto(x.r.Id, x.r.ConfirmationCode, x.FullName, x.r.CheckInDate, x.r.CheckOutDate, x.r.RoomCount, x.r.Status.ToString()))
            .ToListAsync(ct);

        return new PagedResult<ReservationSummaryDto>(items, totalCount, paging.Page, paging.PageSize);
    }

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

        var assignment = await db.RoomAssignments.AsNoTracking()
            .Where(a => a.ReservationId == reservationId)
            .Join(db.Rooms, a => a.RoomId, r => r.Id, (a, r) => new { a.RoomId, r.Number })
            .FirstOrDefaultAsync(ct);

        var dto = new ReservationDto(
            reservation.Id, reservation.ConfirmationCode, reservation.PropertyId, reservation.RoomTypeId,
            guest.Id, guest.FullName, reservation.CheckInDate, reservation.CheckOutDate, reservation.RoomCount,
            reservation.Status.ToString(), nights, assignment?.RoomId, assignment?.Number);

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

    public async Task<Result<IReadOnlyList<AssignableRoomDto>>> GetAssignableRoomsAsync(Guid reservationId, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        if (reservation is null)
        {
            return Result<IReadOnlyList<AssignableRoomDto>>.Failure("Reservation not found.", ResultErrorType.NotFound);
        }

        var conflictingRoomIds = await ConflictingRoomIdsAsync(reservation, excludeReservationId: reservationId, ct);

        var rooms = await db.Rooms.AsNoTracking()
            .Where(r => r.PropertyId == reservation.PropertyId && r.RoomTypeId == reservation.RoomTypeId
                        && !r.IsOutOfOrder && !conflictingRoomIds.Contains(r.Id))
            .OrderBy(r => r.Number)
            .Select(r => new AssignableRoomDto(r.Id, r.Number, r.Floor))
            .ToListAsync(ct);

        return Result<IReadOnlyList<AssignableRoomDto>>.Success(rooms);
    }

    public async Task<Result<ReservationDto>> AssignRoomAsync(Guid reservationId, Guid roomId, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        if (reservation is null)
        {
            return Result<ReservationDto>.Failure("Reservation not found.", ResultErrorType.NotFound);
        }

        if (reservation.Status is not (Domain.Enums.ReservationStatus.Confirmed or Domain.Enums.ReservationStatus.CheckedIn))
        {
            return Result<ReservationDto>.Failure(
                "A room can only be assigned to a confirmed or checked-in reservation.", ResultErrorType.Conflict);
        }

        var room = await db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roomId && r.PropertyId == reservation.PropertyId, ct);
        if (room is null)
        {
            return Result<ReservationDto>.Failure("Room not found for this property.", ResultErrorType.NotFound);
        }

        if (room.RoomTypeId != reservation.RoomTypeId)
        {
            return Result<ReservationDto>.Failure("Room does not match the reservation's room type.", ResultErrorType.Validation);
        }

        if (room.IsOutOfOrder)
        {
            return Result<ReservationDto>.Failure("Room is out of order.", ResultErrorType.Conflict);
        }

        var conflictingRoomIds = await ConflictingRoomIdsAsync(reservation, excludeReservationId: reservationId, ct);
        if (conflictingRoomIds.Contains(roomId))
        {
            return Result<ReservationDto>.Failure(
                "Room is already assigned to another reservation during this stay.", ResultErrorType.Conflict);
        }

        var existing = await db.RoomAssignments.FirstOrDefaultAsync(a => a.ReservationId == reservationId, ct);
        if (existing is not null)
        {
            db.RoomAssignments.Remove(existing);
        }

        db.RoomAssignments.Add(RoomAssignment.Create(reservationId, roomId));
        await db.SaveChangesAsync(ct);

        return await GetByIdAsync(reservationId, ct);
    }

    /// <summary>Rooms already assigned to some other still-active (Confirmed/CheckedIn) reservation whose stay overlaps this one's — a half-open [CheckIn, CheckOut) interval overlap, same convention as the inventory ledger.</summary>
    private async Task<HashSet<Guid>> ConflictingRoomIdsAsync(Reservation reservation, Guid excludeReservationId, CancellationToken ct) =>
        (await db.RoomAssignments.AsNoTracking()
            .Join(db.Reservations, a => a.ReservationId, r => r.Id, (a, r) => new { a.RoomId, r })
            .Where(x => x.r.Id != excludeReservationId
                        && (x.r.Status == Domain.Enums.ReservationStatus.Confirmed || x.r.Status == Domain.Enums.ReservationStatus.CheckedIn)
                        && x.r.CheckInDate < reservation.CheckOutDate && x.r.CheckOutDate > reservation.CheckInDate)
            .Select(x => x.RoomId)
            .ToListAsync(ct)).ToHashSet();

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
