using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using StaySphere.Application.Dtos;

namespace StaySphere.Infrastructure.Caching;

/// <summary>
/// Caches per-property availability search results (one cache entry = every room type's
/// availability for a given date range). Tagged per property so a write that dirties any room
/// type's inventory at that property evicts every cached search for it — by tag, not by tracking
/// individual keys. Registered as a singleton; the Redis L2 registered in AddCachingExtensions is
/// what makes RemoveByTagAsync correct across replicas, unlike BookIt/TaskFlow/ShopSphere's
/// L1-only HybridCache.
/// </summary>
public class AvailabilityCache(HybridCache cache, ILogger<AvailabilityCache> logger)
{
    private static readonly HybridCacheEntryOptions Options = new() { Expiration = TimeSpan.FromMinutes(2) };

    private static string KeyFor(Guid propertyId, DateOnly checkIn, DateOnly checkOut) =>
        $"availability:{propertyId}:{checkIn:yyyyMMdd}:{checkOut:yyyyMMdd}";

    private static string TagFor(Guid propertyId) => $"avail-property:{propertyId}";

    public ValueTask<IReadOnlyList<RoomTypeAvailabilityDto>> GetOrCreateAsync(
        Guid propertyId, DateOnly checkIn, DateOnly checkOut,
        Func<CancellationToken, ValueTask<IReadOnlyList<RoomTypeAvailabilityDto>>> factory, CancellationToken ct) =>
        cache.GetOrCreateAsync(
            KeyFor(propertyId, checkIn, checkOut), factory, Options,
            tags: [TagFor(propertyId)], cancellationToken: ct);

    /// <summary>
    /// Called by every write that dirties the ledger — booking, cancellation, out-of-order,
    /// allotment change — in the same change as the write, per dotnet-caching's invalidation rule.
    /// A cache-invalidation failure (e.g. Redis briefly unreachable) is logged and swallowed rather
    /// than propagated: the write it guards (a paid booking, a cancellation) already committed, and
    /// failing the whole request over a stale-cache risk that self-heals within the entry's
    /// two-minute expiration is a strictly worse outcome than serving one slightly-stale
    /// availability read.
    /// </summary>
    public async ValueTask InvalidateAsync(Guid propertyId, CancellationToken ct)
    {
        try
        {
            await cache.RemoveByTagAsync(TagFor(propertyId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to invalidate availability cache for property {PropertyId}.", propertyId);
        }
    }
}
