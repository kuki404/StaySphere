using StaySphere.Domain.Enums;

namespace StaySphere.Domain.Common;

/// <summary>
/// Display-text mapping for domain enums, kept here rather than in Application/Web so both the API
/// and the Blazor client resolve the same label from the same enum value.
/// </summary>
public static class EnumExtensions
{
    public static string ToDisplayText(this ReservationStatus status) => status switch
    {
        ReservationStatus.Pending => "Pending",
        ReservationStatus.Confirmed => "Confirmed",
        ReservationStatus.CheckedIn => "Checked in",
        ReservationStatus.CheckedOut => "Checked out",
        ReservationStatus.Cancelled => "Cancelled",
        ReservationStatus.NoShow => "No-show",
        _ => status.ToString()
    };

    public static string ToDisplayText(this HousekeepingStatus status) => status switch
    {
        HousekeepingStatus.Dirty => "Dirty",
        HousekeepingStatus.Cleaning => "Cleaning",
        HousekeepingStatus.Clean => "Clean",
        HousekeepingStatus.Inspected => "Inspected",
        _ => status.ToString()
    };

    public static string ToDisplayText(this MaintenanceTicketStatus status) => status switch
    {
        MaintenanceTicketStatus.Open => "Open",
        MaintenanceTicketStatus.InProgress => "In progress",
        MaintenanceTicketStatus.Resolved => "Resolved",
        MaintenanceTicketStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string ToDisplayText(this ShiftStatus status) => status switch
    {
        ShiftStatus.Scheduled => "Scheduled",
        ShiftStatus.InProgress => "In progress",
        ShiftStatus.Completed => "Completed",
        ShiftStatus.NoShow => "No-show",
        ShiftStatus.Cancelled => "Cancelled",
        _ => status.ToString()
    };

    public static string ToDisplayText(this PaymentStatus status) => status switch
    {
        PaymentStatus.Pending => "Pending",
        PaymentStatus.Authorized => "Authorized",
        PaymentStatus.Captured => "Captured",
        PaymentStatus.Failed => "Failed",
        PaymentStatus.Refunded => "Refunded",
        _ => status.ToString()
    };

    public static string ToDisplayText(this StaffRole role) => role switch
    {
        StaffRole.Housekeeper => "Housekeeper",
        StaffRole.Maintenance => "Maintenance",
        StaffRole.Receptionist => "Receptionist",
        StaffRole.Accountant => "Accountant",
        StaffRole.Manager => "Manager",
        _ => role.ToString()
    };
}
