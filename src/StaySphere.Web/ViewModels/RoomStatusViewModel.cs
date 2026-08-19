using MudBlazor;

namespace StaySphere.Web.ViewModels;

public class RoomStatusViewModel
{
    public Guid Id { get; set; }
    public string Number { get; set; } = string.Empty;
    public int Floor { get; set; }
    public string HousekeepingStatus { get; set; } = string.Empty;
    public bool IsOutOfOrder { get; set; }
    public string? OutOfOrderReason { get; set; }

    public Color StatusColor { get; set; }
    public string NextStatus { get; set; } = string.Empty;
}
