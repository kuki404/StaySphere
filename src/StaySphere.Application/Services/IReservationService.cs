using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IReservationService
{
    /// <summary>The flagship operation — see docs/adr/0001. Returns Conflict when the requested
    /// range isn't fully available for every night, never a partial booking.</summary>
    Task<Result<ReservationDto>> CreateAsync(CreateReservationRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<RoomTypeAvailabilityDto>> GetAvailabilityAsync(AvailabilityQuery query, CancellationToken ct = default);

    Task<FrontDeskSummaryDto> GetFrontDeskSummaryAsync(Guid propertyId, DateOnly businessDate, CancellationToken ct = default);

    Task<Result<ReservationDto>> GetByIdAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> ConfirmAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> CheckInAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> CheckOutAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>Cancels the reservation and returns its inventory in the same transaction — guarded against double-cancel under-counting Sold.</summary>
    Task<Result> CancelAsync(Guid reservationId, CancellationToken ct = default);
}
