using MudBlazor;

namespace StaySphere.Web.ViewModels;

/// <summary>
/// UI-shaped counterpart to <see cref="StaySphere.Application.Dtos.ReservationDto"/> — carries
/// display-only fields (chip color, a pre-formatted date range) that have no business meaning and
/// so don't belong on the API contract. Mapster (MapsterConfig) fills these in on the way from DTO
/// to view-model; the API/Application layer never sees this type.
/// </summary>
public class ReservationViewModel
{
    public Guid Id { get; set; }
    public string ConfirmationCode { get; set; } = string.Empty;
    public string GuestFullName { get; set; } = string.Empty;
    public DateOnly CheckInDate { get; set; }
    public DateOnly CheckOutDate { get; set; }
    public int RoomCount { get; set; }
    public string Status { get; set; } = string.Empty;

    public Color StatusColor { get; set; }
    public string DateRangeDisplay { get; set; } = string.Empty;
}
