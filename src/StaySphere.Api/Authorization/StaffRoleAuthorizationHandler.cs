using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using StaySphere.Api.Extensions;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Authorization;

/// <summary>
/// Checked against a real StaffAssignment row for (caller, property) — the resource is the
/// PropertyId a request targets. TaskFlow's ProjectRoleAuthorizationHandler shape: resolve the
/// caller's userId from claims, look up their assignment at this specific property, compare roles.
/// Uses IHttpContextAccessor.RequestAborted for cancellation since HandleRequirementAsync has no
/// CancellationToken parameter of its own — the same idiom TaskFlow uses for the same reason.
/// </summary>
public class StaffRoleAuthorizationHandler(StaySphereDbContext db, IHttpContextAccessor httpContextAccessor)
    : AuthorizationHandler<StaffRoleRequirement, Guid>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, StaffRoleRequirement requirement, Guid propertyId)
    {
        var userId = context.User.GetUserId();
        var cancellationToken = httpContextAccessor.HttpContext?.RequestAborted ?? default;

        var role = await db.StaffAssignments
            .AsNoTracking()
            .Where(a => a.PropertyId == propertyId && a.UserId == userId)
            .Select(a => (StaffRole?)a.Role)
            .FirstOrDefaultAsync(cancellationToken);

        if (role is null)
        {
            return;
        }

        var satisfies = requirement.ExactMatch
            ? role == requirement.Role
            : role >= requirement.Role;

        if (satisfies)
        {
            context.Succeed(requirement);
        }
    }
}
