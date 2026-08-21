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

    /// <summary>The general reservations list — every filter optional. This is what makes a Pending booking findable at all outside the front-desk dashboard's Confirmed-only arrivals tile.</summary>
    Task<PagedResult<ReservationSummaryDto>> ListAsync(ListReservationsQuery query, CancellationToken ct = default);

    Task<Result<ReservationDto>> GetByIdAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> ConfirmAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> CheckInAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result> CheckOutAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>Cancels the reservation and returns its inventory in the same transaction — guarded against double-cancel under-counting Sold.</summary>
    Task<Result> CancelAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>Physical rooms of the reservation's room type, in its property, not out of order, and free for every night of the stay.</summary>
    Task<Result<IReadOnlyList<AssignableRoomDto>>> GetAssignableRoomsAsync(Guid reservationId, CancellationToken ct = default);

    /// <summary>Assigns (or reassigns) the physical room a reservation will occupy — see RoomAssignment. Requires the reservation to be Confirmed or CheckedIn.</summary>
    Task<Result<ReservationDto>> AssignRoomAsync(Guid reservationId, Guid roomId, CancellationToken ct = default);
}
