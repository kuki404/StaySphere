using Microsoft.AspNetCore.Identity;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Entities;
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
        ITokenService tokenService, CancellationToken ct)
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
