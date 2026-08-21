using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IGuestService
{
    Task<PagedResult<GuestSummaryDto>> SearchAsync(string? search, int page, int pageSize, CancellationToken ct = default);

    Task<Result<GuestProfileDto>> GetProfileAsync(Guid guestId, CancellationToken ct = default);

    Task<Result<GuestProfileDto>> UpdateContactInfoAsync(Guid guestId, string? phone, string? notes, CancellationToken ct = default);
}
