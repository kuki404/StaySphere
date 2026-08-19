using StaySphere.Application.Dtos;

namespace StaySphere.Web.Services;

/// <summary>
/// Scoped, circuit-lifetime cache of the properties the current user is staff at and which one is
/// currently selected — every page reads CurrentPropertyId instead of re-fetching "my properties"
/// itself. A user with more than one property (a multi-property StaffAssignment) sees a selector in
/// the app bar; most seeded demo users have exactly one, so it's set automatically here.
/// </summary>
public class PropertyState(StaySphereApiClient apiClient)
{
    public IReadOnlyList<PropertyDto> Properties { get; private set; } = [];
    public PropertyDto? Current { get; private set; }

    public event Action? Changed;

    public async Task InitializeAsync()
    {
        Properties = await apiClient.GetMyPropertiesAsync() ?? [];
        Current ??= Properties.FirstOrDefault();
        Changed?.Invoke();
    }

    public void SetCurrent(Guid propertyId)
    {
        var match = Properties.FirstOrDefault(p => p.Id == propertyId);
        if (match is not null)
        {
            Current = match;
            Changed?.Invoke();
        }
    }
}
