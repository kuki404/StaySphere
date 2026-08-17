using Microsoft.AspNetCore.Identity;

namespace StaySphere.Infrastructure.Identity;

/// <summary>
/// TenantId is set once at registration/invitation and never changes — it is what the JWT's
/// tenant_id claim is minted from (see JwtTokenService). Staff-level roles/permissions live in
/// StaffAssignment (Domain), not here — this class only carries what Identity itself needs plus
/// tenant membership.
/// </summary>
public class ApplicationUser : IdentityUser<Guid>
{
    public Guid TenantId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
