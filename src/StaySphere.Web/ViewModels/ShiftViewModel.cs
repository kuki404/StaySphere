using MudBlazor;

namespace StaySphere.Web.ViewModels;

public class ShiftViewModel
{
    public Guid Id { get; set; }
    public string EmployeeDisplayName { get; set; } = string.Empty;
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public string Position { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public double ScheduledHours { get; set; }

    public Color StatusColor { get; set; }
    public string TimeRangeDisplay { get; set; } = string.Empty;
}
