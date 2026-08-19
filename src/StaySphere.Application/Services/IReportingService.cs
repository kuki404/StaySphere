using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IReportingService
{
    Task<OccupancyReportDto> GetOccupancySummaryAsync(Guid propertyId, DateOnly from, DateOnly to, CancellationToken ct = default);

    IAsyncEnumerable<DailyOccupancyRow> StreamDailyOccupancyAsync(Guid propertyId, DateOnly from, DateOnly to, CancellationToken ct = default);
}
