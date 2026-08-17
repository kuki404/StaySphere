using Microsoft.AspNetCore.Authorization;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Authorization;

/// <summary>
/// Resource-based requirement checked against a specific PropertyId (the resource), not a static
/// policy — a role claim on the JWT is never sufficient on its own (docs/adr/0002). ExactMatch
/// distinguishes the two shapes StaffRole's doc comment calls out: "at least this privileged"
/// (ExactMatch: false, uses >=) versus "this role specifically" (ExactMatch: true) for actions like
/// "mark a room clean" that a more senior but differently-skilled role shouldn't be able to do.
/// </summary>
public class StaffRoleRequirement(StaffRole role, bool exactMatch = false) : IAuthorizationRequirement
{
    public StaffRole Role { get; } = role;
    public bool ExactMatch { get; } = exactMatch;
}
