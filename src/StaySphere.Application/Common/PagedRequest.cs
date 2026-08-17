using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Common;

/// <summary>Offset paging for admin/back-office lists where a total/page count is genuinely useful. See KeysetPagedRequest for high-traffic reads.</summary>
public record PagedRequest([Range(1, int.MaxValue)] int Page = 1, [Range(1, 100)] int PageSize = 20)
{
    public const int MaxPageSize = 100;
    public int Skip => (Page - 1) * PageSize;
}

public record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}
