using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StaySphere.Application.Services;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.BackgroundJobs;

/// <summary>
/// BackgroundService + PeriodicTimer, BookIt's pattern (deliberately not a third-party scheduler
/// like Hangfire — see docs/adr). Every tick, sweeps every property and runs the night audit for
/// any whose local time has passed its BusinessDateRolloverHour for the current business date.
/// NightAuditService.RunForPropertyAsync is idempotent per (PropertyId, BusinessDate), so calling
/// it again on a later tick after it already ran that night is a cheap no-op, not a bug.
/// </summary>
public class NightAuditBackgroundService(
    IServiceScopeFactory scopeFactory, ILogger<NightAuditBackgroundService> logger, TimeProvider timeProvider) : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval, timeProvider);

        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Night audit sweep failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// The per-tick sweep, split out from <see cref="ExecuteAsync"/> so a test can drive one sweep
    /// synchronously against a controlled <see cref="TimeProvider"/> without waiting on the timer loop.
    /// </summary>
    public async Task SweepAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var auditService = scope.ServiceProvider.GetRequiredService<INightAuditService>();

        // IgnoreQueryFilters: this sweep has no HttpContext/tenant claim to filter by (it's an
        // unattended system job, not a per-tenant request) and must see every property across
        // every tenant to do its job — see the identical note on NightAuditService.RunForPropertyAsync.
        var properties = await db.Properties.IgnoreQueryFilters().AsNoTracking()
            .Select(p => new { p.Id, p.TimeZoneId, p.BusinessDateRolloverHour })
            .ToListAsync(ct);

        foreach (var property in properties)
        {
            var localNow = ConvertToLocalTime(timeProvider.GetUtcNow().UtcDateTime, property.TimeZoneId);
            if (localNow.Hour < property.BusinessDateRolloverHour)
            {
                continue;
            }

            var result = await auditService.RunForPropertyAsync(property.Id, ct);
            if (result.Succeeded && !result.Value!.AlreadyRun)
            {
                logger.LogInformation(
                    "Night audit completed for property {PropertyId}: {ChargesPosted} room charges posted, {NoShows} no-shows flagged.",
                    property.Id, result.Value.RoomChargesPosted, result.Value.NoShowsFlagged);
            }
        }
    }

    private static DateTime ConvertToLocalTime(DateTime utcNow, string timeZoneId)
    {
        try
        {
            var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return utcNow; // fall back to UTC rather than skip the property entirely
        }
    }
}
