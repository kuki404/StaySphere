using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Properties;

public static class PropertiesEndpoints
{
    public static void MapProperties(this IEndpointRouteBuilder app)
    {
        // "Mine" — no admin-list-all-properties endpoint exists, deliberately: a staff member only
        // ever needs the properties they're actually assigned to (StaffAssignment), which is also
        // the tenant-isolation-respecting way to answer "what can this user see" without a
        // separate authorization check on every row.
        app.MapGet("/api/properties/mine", GetMine)
            .Produces<IReadOnlyList<PropertyDto>>();
    }

    private static async Task<IResult> GetMine(StaySphereDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var userId = user.GetUserId();

        var properties = await db.StaffAssignments.AsNoTracking()
            .Where(a => a.UserId == userId)
            .Join(db.Properties, a => a.PropertyId, p => p.Id, (a, p) => p)
            .Select(p => new PropertyDto(p.Id, p.Name, p.Currency, p.CurrentBusinessDate))
            .ToListAsync(ct);

        return TypedResults.Ok(properties);
    }
}
