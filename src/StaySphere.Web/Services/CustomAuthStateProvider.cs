using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace StaySphere.Web.Services;

/// <summary>
/// Async and self-restoring (not MainLayout calling AuthSession.RestoreAsync() explicitly) so a
/// direct/bookmarked visit to any page still recovers the session on F5, not just navigation
/// within the app.
/// </summary>
public class CustomAuthStateProvider : AuthenticationStateProvider, IDisposable
{
    private readonly AuthSession session;
    private bool restoreAttempted;

    public CustomAuthStateProvider(AuthSession session)
    {
        this.session = session;
        session.Changed += OnChanged;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        // The framework calls this during BOTH the static prerender pass (no JS interop yet — F5
        // persistence can't be read) and the later interactive pass on the same circuit (JS
        // interop is live). Retrying here means a page that survives to the interactive render
        // still recovers the session on F5, instead of only working for in-app navigation.
        if (!restoreAttempted && session.Current is null)
        {
            restoreAttempted = true;
            try
            {
                await session.RestoreAsync();
            }
            catch (InvalidOperationException)
            {
                restoreAttempted = false; // prerendering; retry later once JS interop is live
            }
        }

        var auth = session.Current;
        if (auth is null)
        {
            return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, auth.UserId.ToString()),
            new(ClaimTypes.Name, auth.DisplayName),
            new("tenant_id", auth.TenantId.ToString())
        };

        var identity = new ClaimsIdentity(claims, authenticationType: "jwt");
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    private void OnChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    public void Dispose() => session.Changed -= OnChanged;
}
