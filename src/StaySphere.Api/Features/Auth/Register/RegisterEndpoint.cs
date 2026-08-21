using Microsoft.AspNetCore.Identity;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Identity;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Auth.Register;

public static class RegisterEndpoint
{
    public static void MapRegister(this IEndpointRouteBuilder app)
    {
        app.MapPost("/register", Handle)
            .AllowAnonymous()
            .Produces<AuthResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();
    }

    /// <summary>
    /// Creates a new Tenant (hotel group) and its first user. Deliberately returns the same
    /// generic failure for "email already registered" as any other validation failure — an
    /// account-enumeration guard, not just a UX choice (see the Security table in the plan).
    /// </summary>
    private static async Task<IResult> Handle(
        RegisterRequest request, UserManager<ApplicationUser> userManager, StaySphereDbContext db,
        ITokenService tokenService, TimeProvider timeProvider, CancellationToken ct)
    {
        var tenant = Tenant.Create(request.TenantName);
        db.Tenants.Add(tenant);

        var user = new ApplicationUser
        {
            // IdentityUser<Guid> does not auto-generate Id in its constructor — see the identical
            // comment in DbInitializer for why this must be set explicitly.
            Id = Guid.NewGuid(),
            UserName = request.Email,
            Email = request.Email,
            EmailConfirmed = true,
            TenantId = tenant.Id,
            DisplayName = request.DisplayName
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["registration"] = ["Could not complete registration with the details provided."]
            });
        }

        // A Tenant + user alone is a dead end: every page reads PropertyState from
        // GET /api/properties/mine, which is empty until a StaffAssignment exists somewhere. Seed
        // one starter Property with the registering user as its Manager (plus the matching
        // Employee row Scheduling needs to offer them as a pickable employee) so the account is
        // immediately usable — same shape as DbInitializer's demo-tenant seeding, minus the demo
        // rooms/rates, which the user can add themselves once inside the app.
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var property = Property.Create(tenant.Id, $"{request.TenantName} — Main Property", "UTC", "EUR", today);
        db.Properties.Add(property);
        db.StaffAssignments.Add(StaffAssignment.Create(tenant.Id, property.Id, user.Id, StaffRole.Manager));
        db.Employees.Add(Employee.Create(tenant.Id, property.Id, user.Id, StaffRole.Manager.ToString(), new Money(28m, "EUR")));

        await db.SaveChangesAsync(ct);

        var accessToken = tokenService.CreateAccessToken(new TokenSubject(user.Id, tenant.Id, user.Email!, user.DisplayName));
        var (rawRefreshToken, refreshTokenHash) = tokenService.CreateRefreshToken();

        db.RefreshTokens.Add(RefreshToken.CreateNewFamily(user.Id, refreshTokenHash, TimeSpan.FromDays(30)));
        await db.SaveChangesAsync(ct);

        var response = new AuthResponse(
            accessToken.Value, accessToken.ExpiresAtUtc, rawRefreshToken, user.Id, tenant.Id, user.DisplayName);

        return TypedResults.Created("/api/auth/me", response);
    }
}
