using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Entities;
using StaySphere.Infrastructure.Identity;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Features.Auth.Refresh;

public static class RefreshEndpoint
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public static void MapRefresh(this IEndpointRouteBuilder app)
    {
        app.MapPost("/refresh", Handle)
            .AllowAnonymous()
            .Produces<AuthResponse>()
            .Produces(StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// Rotation + reuse detection: every refresh issues a new token and revokes the one just
    /// presented. If a token that's already revoked is presented again, that is a signal it was
    /// captured and used by both the legitimate client and an attacker — the whole family
    /// (every token descended from the same original login) is revoked, not just the one
    /// presented, so the stolen copy can't keep working either.
    /// </summary>
    private static async Task<IResult> Handle(
        RefreshRequest request, StaySphereDbContext db, UserManager<ApplicationUser> userManager,
        ITokenService tokenService, TimeProvider timeProvider, CancellationToken ct)
    {
        var presentedHash = tokenService.HashRefreshToken(request.RefreshToken);
        var storedToken = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == presentedHash, ct);

        if (storedToken is null)
        {
            return TypedResults.Unauthorized();
        }

        if (storedToken.RevokedAtUtc is not null)
        {
            await db.RefreshTokens
                .Where(t => t.UserId == storedToken.UserId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, timeProvider.GetUtcNow().UtcDateTime), ct);

            return TypedResults.Unauthorized();
        }

        if (!storedToken.IsActive)
        {
            return TypedResults.Unauthorized();
        }

        var user = await userManager.FindByIdAsync(storedToken.UserId.ToString());
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var accessToken = tokenService.CreateAccessToken(new TokenSubject(user.Id, user.TenantId, user.Email!, user.DisplayName));
        var (rawRefreshToken, refreshTokenHash) = tokenService.CreateRefreshToken();

        var nextToken = RefreshToken.CreateInFamily(user.Id, storedToken.FamilyId, refreshTokenHash, RefreshTokenLifetime);
        db.RefreshTokens.Add(nextToken);

        // Captured from the entity we already hold, not re-queried — avoids a race where a
        // concurrent request could observe this token as still-active between the query above and
        // this write.
        storedToken.Revoke(nextToken.Id);

        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(new AuthResponse(
            accessToken.Value, accessToken.ExpiresAtUtc, rawRefreshToken, user.Id, user.TenantId, user.DisplayName));
    }
}
