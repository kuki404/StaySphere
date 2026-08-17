using Microsoft.AspNetCore.Http;
using StaySphere.Application.Abstractions;

namespace StaySphere.Infrastructure.Multitenancy;

/// <summary>
/// Reads the tenant_id claim from the current HttpContext's validated JWT. Deliberately does NOT
/// read any header, query string, or route value: those are attacker-controlled input. See
/// docs/adr/0002 and ICurrentTenantProvider's doc comment.
/// </summary>
public class CurrentTenantProvider(IHttpContextAccessor httpContextAccessor) : ICurrentTenantProvider
{
    public Guid? TenantId
    {
        get
        {
            var claim = httpContextAccessor.HttpContext?.User.FindFirst("tenant_id")?.Value;
            return Guid.TryParse(claim, out var tenantId) ? tenantId : null;
        }
    }
}
