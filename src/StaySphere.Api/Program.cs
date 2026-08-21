using StaySphere.Api.Extensions;
using StaySphere.Api.Features.Auth;
using StaySphere.Api.Features.Guests;
using StaySphere.Api.Features.Housekeeping;
using StaySphere.Api.Features.Inventory;
using StaySphere.Api.Features.Maintenance;
using StaySphere.Api.Features.NightAudit;
using StaySphere.Api.Features.Payments;
using StaySphere.Api.Features.Properties;
using StaySphere.Api.Features.Reports;
using StaySphere.Api.Features.Reservations;
using StaySphere.Api.Features.Scheduling;
using StaySphere.Api.Middleware;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Services;
using StaySphere.Infrastructure.BackgroundJobs;
using StaySphere.Infrastructure.Caching;
using StaySphere.Infrastructure.Hubs;
using StaySphere.Infrastructure.Payments;
using StaySphere.Infrastructure.Seed;
using StaySphere.Infrastructure.Services;

var builder = WebApplication.CreateBuilder(args);

// Each Add* call below is one focused registration file under Extensions/ — see docs/adr/0004 for
// why this project splits Program.cs this way instead of BookIt/TaskFlow/ShopSphere's single flat
// file.
builder.AddPersistence();
builder.AddIdentityAndAuth();
builder.AddRateLimiting();
builder.AddCorsPolicy();
builder.AddAppHealthChecks();
builder.AddCaching();
builder.AddObservability();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AvailabilityCache>();
builder.Services.AddScoped<IReservationService, ReservationService>();
builder.Services.AddScoped<IHousekeepingService, HousekeepingService>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddScoped<ISchedulingService, SchedulingService>();
builder.Services.AddScoped<IFolioService, FolioService>();
builder.Services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();
builder.Services.AddScoped<INightAuditService, NightAuditService>();
builder.Services.AddHostedService<NightAuditBackgroundService>();
builder.Services.AddScoped<IReportingService, ReportingService>();
builder.Services.AddScoped<IGuestService, GuestService>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddSignalR();

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

// Startup migration is a Development-only convenience — it races itself under scale-out and has
// no place in a multi-instance production deployment (docs/adr note: `dotnet ef migrations
// bundle` is the CI artifact for that). Docker Compose's demo deployment still wants a
// zero-touch first run, so this also runs when explicitly opted in via config.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue("MigrateOnStartup", false))
{
    await DbInitializer.RunAsync(app.Services);
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

// HSTS is production-only on purpose: enabling it in Development pins localhost to HTTPS in the
// browser's HSTS cache and breaks plain-HTTP local debugging in a way that persists after the
// setting is removed.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseCors(AddCorsExtensions.WebClientPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuth();
app.MapReservations();
app.MapHousekeeping();
app.MapMaintenance();
app.MapScheduling();
app.MapPayments();
app.MapNightAudit();
app.MapReports();
app.MapProperties();
app.MapGuests();
app.MapInventory();
app.MapHub<HousekeepingHub>("/hubs/housekeeping");

app.MapAppHealthChecks();

app.Run();

// Needed for WebApplicationFactory<Program> in the integration test project.
public partial class Program;
