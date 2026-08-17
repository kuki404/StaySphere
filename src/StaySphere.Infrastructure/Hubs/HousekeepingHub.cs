using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Hubs;

public static class HousekeepingHubGroups
{
    public static string ForProperty(Guid propertyId) => $"property-{propertyId}";
}

/// <summary>
/// One hub, one group per property. TaskFlow's BoardHub pattern: [Authorize] proves identity;
/// JoinPropertyAsync separately re-checks a real StaffAssignment row before adding the caller to
/// the group — joining a SignalR group is not itself authorization, a hub method is an endpoint
/// too. A housekeeper marking a room clean on a phone broadcasts to every other device watching
/// the same property's status board, including the front desk.
/// </summary>
[Authorize]
public class HousekeepingHub(StaySphereDbContext db) : Hub
{
    public async Task JoinPropertyAsync(Guid propertyId)
    {
        var userId = GetUserId();
        var isStaffAtProperty = userId is not null && await db.StaffAssignments
            .AsNoTracking()
            .AnyAsync(a => a.PropertyId == propertyId && a.UserId == userId, Context.ConnectionAborted);

        if (!isStaffAtProperty)
        {
            throw new HubException("You are not assigned to this property.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, HousekeepingHubGroups.ForProperty(propertyId));
    }

    public Task LeavePropertyAsync(Guid propertyId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, HousekeepingHubGroups.ForProperty(propertyId));

    private Guid? GetUserId()
    {
        var value = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? Context.User?.FindFirst("sub")?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
