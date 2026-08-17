using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Authorization;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Extensions;

public static class AuthorizationServiceExtensions
{
    /// <summary>Resource-based check against the real StaffAssignment row for this property — a role claim on the JWT is never sufficient on its own (docs/adr/0002).</summary>
    public static async Task<bool> IsAuthorizedForPropertyAsync(
        this IAuthorizationService authorizationService, ClaimsPrincipal user, Guid propertyId, StaffRole minimumRole, bool exactMatch = false)
    {
        var result = await authorizationService.AuthorizeAsync(user, propertyId, new StaffRoleRequirement(minimumRole, exactMatch));
        return result.Succeeded;
    }
}
