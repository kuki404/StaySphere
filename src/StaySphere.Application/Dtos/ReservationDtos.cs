using System.ComponentModel.DataAnnotations;
using StaySphere.Application.Common;

namespace StaySphere.Application.Dtos;

public record CreateReservationRequest(
    [Required] Guid PropertyId,
    [Required] Guid RoomTypeId,
    [Required] Guid RatePlanId,
    [Required] DateOnly CheckInDate,
    [Required] DateOnly CheckOutDate,
    [Range(1, 10)] int RoomCount,
    [Required, StringLength(200, MinimumLength = 1)] string GuestFirstName,
    [Required, StringLength(200, MinimumLength = 1)] string GuestLastName,
    [Required, EmailAddress, StringLength(320)] string GuestEmail)
    : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CheckInDate >= CheckOutDate)
        {
            yield return new ValidationResult(
                "Check-in date must be before check-out date.", [nameof(CheckInDate), nameof(CheckOutDate)]);
        }

        if (CheckInDate < DateOnly.FromDateTime(DateTime.UtcNow.Date))
        {
            yield return new ValidationResult("Check-in date cannot be in the past.", [nameof(CheckInDate)]);
        }
    }
}

public record ReservationNightDto(DateOnly Date, decimal PriceAmount, string PriceCurrency);

public record ReservationDto(
    Guid Id, string ConfirmationCode, Guid PropertyId, Guid RoomTypeId, Guid GuestId,
    string GuestFullName, DateOnly CheckInDate, DateOnly CheckOutDate, int RoomCount,
    string Status, IReadOnlyList<ReservationNightDto> Nights,
    Guid? AssignedRoomId = null, string? AssignedRoomNumber = null);

/// <summary>A physical room that could be assigned to a reservation — same room type, in the property, not out of order, and not already assigned to another active reservation over an overlapping date range.</summary>
public record AssignableRoomDto(Guid Id, string Number, int Floor);

public record AssignRoomRequest([Required] Guid RoomId);

public record AvailabilityQuery(
    [Required] Guid PropertyId, [Required] DateOnly CheckInDate, [Required] DateOnly CheckOutDate);

public record RoomTypeAvailabilityDto(
    Guid RoomTypeId, string RoomTypeName, Guid RatePlanId, int MinAvailable, decimal PricePerNight, string Currency);

public record ReservationSummaryDto(
    Guid Id, string ConfirmationCode, string GuestFullName, DateOnly CheckInDate, DateOnly CheckOutDate, int RoomCount, string Status);

/// <summary>The front desk dashboard's three buckets for one business date — arrivals not yet checked in, everyone currently in-house, and the subset of in-house guests due out today.</summary>
public record FrontDeskSummaryDto(
    IReadOnlyList<ReservationSummaryDto> Arrivals, IReadOnlyList<ReservationSummaryDto> InHouse, IReadOnlyList<ReservationSummaryDto> Departures);

/// <summary>
/// The general-purpose reservations list — the screen that was missing entirely. Every filter is
/// optional: with none set, this returns every reservation for the property, newest first, so a
/// Pending booking that the front-desk dashboard's Confirmed-only arrivals tile can't show is
/// always findable here.
/// </summary>
public record ListReservationsQuery(
    [Required] Guid PropertyId, string? Status = null, DateOnly? CheckInFrom = null, DateOnly? CheckInTo = null,
    string? Search = null, int Page = 1, int PageSize = 20)
{
    public PagedRequest ToPagedRequest() => new(Page, PageSize);
}
