using StaySphere.Api.Features.Auth.Login;
using StaySphere.Api.Features.Auth.Refresh;
using StaySphere.Api.Features.Auth.Register;

namespace StaySphere.Api.Features.Auth;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        group.MapRegister();
        group.MapLogin();
        group.MapRefresh();
    }
}
