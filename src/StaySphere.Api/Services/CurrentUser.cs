using StaySphere.Api.Extensions;
using StaySphere.Application.Abstractions;

namespace StaySphere.Api.Services;

/// <summary>`.RequireAuthorization()` already guarantees an authenticated principal by the time an endpoint runs — this stops every handler re-parsing claims by hand.</summary>
public class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid Id => httpContextAccessor.HttpContext?.User.GetUserId()
        ?? throw new InvalidOperationException("No authenticated user in context.");

    public string? Email => httpContextAccessor.HttpContext?.User.FindFirst(
        System.Security.Claims.ClaimTypes.Email)?.Value;
}
