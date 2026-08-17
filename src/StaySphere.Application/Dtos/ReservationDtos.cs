using System.ComponentModel.DataAnnotations;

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
    string Status, IReadOnlyList<ReservationNightDto> Nights);

public record AvailabilityQuery(
    [Required] Guid PropertyId, [Required] DateOnly CheckInDate, [Required] DateOnly CheckOutDate);

public record RoomTypeAvailabilityDto(
    Guid RoomTypeId, string RoomTypeName, int MinAvailable, decimal PricePerNight, string Currency);
