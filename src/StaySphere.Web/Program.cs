using Microsoft.AspNetCore.Authentication.Cookies;
using MudBlazor.Services;
using StaySphere.Web;
using StaySphere.Web.Components;
using StaySphere.Web.Mapping;
using StaySphere.Web.Services;

MapsterConfig.Configure();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();

// This Web app never actually signs a cookie in — auth state comes from
// CustomAuthStateProvider, backed by the JWT the Api issued. A default scheme still has to be
// registered because AuthorizeRouteView runs through ASP.NET Core's own authorization middleware
// during the initial (static) render before the interactive circuit takes over. LoginPath must
// point at this app's real "/login" route — a direct/bookmarked visit to an [Authorize] page while
// logged out is challenged here, and ASP.NET Core's default "/Account/Login" 404s since no such
// page exists in this app.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => options.LoginPath = "/login");
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddScoped<AuthSession>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider, CustomAuthStateProvider>();
builder.Services.AddScoped<ThemeService>();
builder.Services.AddScoped<PropertyState>();

// Deliberately NOT a DelegatingHandler registered via AddHttpMessageHandler: IHttpClientFactory
// builds and pools message handlers from its OWN internal DI scope (HandlerLifetime, default
// 2 minutes), separate from the calling circuit's scope — a scoped AuthSession captured by a
// pooled handler's constructor can end up reused across different users' requests during that
// pooling window, silently attaching one user's bearer token to another's call. StaySphereApiClient
// itself IS constructed in the caller's normal scope (that's what makes a typed client "typed"),
// so it attaches the token itself, inside SendAsync, where AuthSession is guaranteed correct.
var apiBaseUrl = builder.Configuration["Api:BaseUrl"] ?? "http://localhost:5101";
builder.Services.AddHttpClient<StaySphereApiClient>(client => client.BaseAddress = new Uri(apiBaseUrl));
builder.Services.AddSingleton(_ => new Uri(apiBaseUrl)); // the SignalR hub connection needs this too

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
