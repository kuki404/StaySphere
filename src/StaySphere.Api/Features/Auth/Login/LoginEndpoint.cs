using Microsoft.AspNetCore.Identity;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Entities;
using StaySphere.Infrastructure.Identity;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Auth.Login;

public static class LoginEndpoint
{
    public static void MapLogin(this IEndpointRouteBuilder app)
    {
        app.MapPost("/login", Handle)
            .AllowAnonymous()
            .Produces<AuthResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status423Locked);
    }

    /// <summary>
    /// Unknown email and wrong password return the identical 401 — never distinguish them, or the
    /// response itself becomes an account-enumeration oracle. Lockout (5 failed attempts / 15 min,
    /// configured on AddIdentityCore) surfaces as 423, which IS allowed to differ, because it
    /// doesn't reveal whether the password was actually correct — only that the account exists and
    /// is temporarily locked.
    /// </summary>
    private static async Task<IResult> Handle(
        LoginRequest request, UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager,
        StaySphereDbContext db, ITokenService tokenService, CancellationToken ct)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);

        if (result.IsLockedOut)
        {
            return TypedResults.StatusCode(StatusCodes.Status423Locked);
        }

        if (!result.Succeeded)
        {
            return TypedResults.Unauthorized();
        }

        var accessToken = tokenService.CreateAccessToken(new TokenSubject(user.Id, user.TenantId, user.Email!, user.DisplayName));
        var (rawRefreshToken, refreshTokenHash) = tokenService.CreateRefreshToken();

        db.RefreshTokens.Add(RefreshToken.CreateNewFamily(user.Id, refreshTokenHash, TimeSpan.FromDays(30)));
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new AuthResponse(
            accessToken.Value, accessToken.ExpiresAtUtc, rawRefreshToken, user.Id, user.TenantId, user.DisplayName));
    }
}
