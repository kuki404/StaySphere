namespace StaySphere.Domain.Enums;

/// <summary>
/// Ordered numerically so a resource-based authorization check can compare
/// <c>assignment.Role >= requirement.MinimumRole</c> for "at least this privileged", the same
/// pattern TaskFlow's ProjectRole uses. The ordering below reflects breadth of what the role is
/// trusted to touch operationally (floor roles first, money/oversight last) — it is NOT an
/// organizational seniority ranking, and it does not hold for every check in the system: some
/// actions (e.g. "mark a room clean") require the Housekeeper role specifically, not "any role
/// ranked at or above Housekeeper" — those checks compare equality, not `>=`. See
/// Api/Authorization/StaffRoleAuthorizationHandler for both shapes.
/// </summary>
public enum StaffRole
{
    Housekeeper = 0,
    Maintenance = 1,
    Receptionist = 2,
    Accountant = 3,
    Manager = 4
}
