using Mapster;
using MudBlazor;
using StaySphere.Application.Dtos;
using StaySphere.Web.ViewModels;

namespace StaySphere.Web.Mapping;

/// <summary>
/// Registers DTO -> ViewModel mappings once at startup (see Program.cs) so every page calls the
/// same `.Adapt&lt;T&gt;()` extension instead of hand-rolling the same field-by-field copy
/// everywhere. Only the display-only fields need explicit `.Map(...)` calls below — Mapster
/// copies same-named properties automatically by convention.
/// </summary>
public static class MapsterConfig
{
    public static void Configure()
    {
        TypeAdapterConfig<ReservationDto, ReservationViewModel>.NewConfig()
            .Map(dest => dest.StatusColor, src => ToReservationStatusColor(src.Status))
            .Map(dest => dest.DateRangeDisplay, src => $"{src.CheckInDate:MMM d} – {src.CheckOutDate:MMM d, yyyy}");

        TypeAdapterConfig<RoomStatusDto, RoomStatusViewModel>.NewConfig()
            .Map(dest => dest.StatusColor, src => ToHousekeepingStatusColor(src.HousekeepingStatus))
            .Map(dest => dest.NextStatus, src => ToNextHousekeepingStatus(src.HousekeepingStatus));

        TypeAdapterConfig<ShiftDto, ShiftViewModel>.NewConfig()
            .Map(dest => dest.StatusColor, src => ToShiftStatusColor(src.Status))
            .Map(dest => dest.TimeRangeDisplay, src => $"{src.StartUtc:ddd d MMM, HH:mm}–{src.EndUtc:HH:mm}");
    }

    private static Color ToReservationStatusColor(string status) => status switch
    {
        "Pending" => Color.Warning,
        "Confirmed" => Color.Info,
        "CheckedIn" => Color.Primary,
        "CheckedOut" => Color.Success,
        "Cancelled" => Color.Default,
        "NoShow" => Color.Error,
        _ => Color.Default
    };

    private static Color ToHousekeepingStatusColor(string status) => status switch
    {
        "Dirty" => Color.Error,
        "Cleaning" => Color.Warning,
        "Clean" => Color.Info,
        "Inspected" => Color.Success,
        _ => Color.Default
    };

    private static string ToNextHousekeepingStatus(string status) => status switch
    {
        "Dirty" => "Cleaning",
        "Cleaning" => "Clean",
        "Clean" => "Inspected",
        "Inspected" => "Dirty",
        _ => "Dirty"
    };

    private static Color ToShiftStatusColor(string status) => status switch
    {
        "Scheduled" => Color.Info,
        "InProgress" => Color.Primary,
        "Completed" => Color.Success,
        "NoShow" => Color.Error,
        "Cancelled" => Color.Default,
        _ => Color.Default
    };
}
