namespace StaySphere.Domain.Enums;

/// <summary>Forward-only state machine: Dirty -> Cleaning -> Clean -> Inspected -> (back to Dirty on next checkout).</summary>
public enum HousekeepingStatus
{
    Dirty = 0,
    Cleaning = 1,
    Clean = 2,
    Inspected = 3
}
