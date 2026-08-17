using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace StaySphere.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        return Guid.TryParse(value, out var userId)
            ? userId
            : throw new InvalidOperationException("No authenticated user id in the current context.");
    }

    public static Guid GetTenantId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue("tenant_id");
        return Guid.TryParse(value, out var tenantId)
            ? tenantId
            : throw new InvalidOperationException("No tenant_id claim in the current context.");
    }
}
