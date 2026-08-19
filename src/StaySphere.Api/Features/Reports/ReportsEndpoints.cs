using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using StaySphere.Api.Extensions;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Enums;

namespace StaySphere.Api.Features.Reports;

public static class ReportsEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/properties/{propertyId:guid}/reports");

        group.MapGet("/occupancy", GetOccupancySummary)
            .Produces<OccupancyReportDto>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapGet("/occupancy/export", ExportDailyOccupancyCsv)
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .Produces(StatusCodes.Status403Forbidden);
    }

    // Accountant minimum — the same tier as refunds and labour cost: financial numbers, not a
    // front-desk/housekeeping concern.
    private static async Task<IResult> GetOccupancySummary(
        Guid propertyId, DateOnly from, DateOnly to, IReportingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Accountant))
        {
            return TypedResults.Forbid();
        }

        return TypedResults.Ok(await service.GetOccupancySummaryAsync(propertyId, from, to, ct));
    }

    private static async Task<IResult> ExportDailyOccupancyCsv(
        Guid propertyId, DateOnly from, DateOnly to, IReportingService service,
        IAuthorizationService authorizationService, ClaimsPrincipal user, HttpResponse response, CancellationToken ct)
    {
        if (!await authorizationService.IsAuthorizedForPropertyAsync(user, propertyId, StaffRole.Accountant))
        {
            return TypedResults.Forbid();
        }

        response.ContentType = "text/csv";
        response.Headers.ContentDisposition = $"attachment; filename=\"occupancy-{from:yyyy-MM-dd}-to-{to:yyyy-MM-dd}.csv\"";
        await response.WriteAsync("Date,Available,Sold,OccupancyPercent,Revenue\r\n", ct);

        // CultureInfo.InvariantCulture explicitly — string interpolation on a decimal otherwise
        // uses the server process's current culture, which on a non-US-locale host formats
        // decimals with a comma (e.g. "16,7"). In a comma-SEPARATED file that silently inserts an
        // extra field into every row, corrupting the CSV structure rather than throwing — caught
        // only by opening the exported file, not by any test that reads the response as a string.
        await foreach (var row in service.StreamDailyOccupancyAsync(propertyId, from, to, ct))
        {
            var line = string.Create(CultureInfo.InvariantCulture,
                $"{row.Date:yyyy-MM-dd},{row.Available},{row.Sold},{row.OccupancyPercent},{row.Revenue}\r\n");
            await response.WriteAsync(line, ct);
        }

        return TypedResults.Empty;
    }
}
