namespace StaySphere.Api.Extensions;

public static class AddCachingExtensions
{
    /// <summary>
    /// Redis sits behind HybridCache as its L2/distributed tier (per dotnet-caching's rule #1) —
    /// feature code (AvailabilityCache) only ever calls HybridCache; nothing outside this method
    /// touches StackExchangeRedis directly. This is what makes tag-based invalidation correct
    /// across more than one Api replica, which an L1-only HybridCache (as in BookIt/TaskFlow/
    /// ShopSphere) cannot guarantee.
    /// </summary>
    public static WebApplicationBuilder AddCaching(this WebApplicationBuilder builder)
    {
        var redisConnectionString = builder.Configuration["Redis:ConnectionString"];

        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            builder.Services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisConnectionString;
                options.InstanceName = "StaySphere:";
            });
        }

        builder.Services.AddHybridCache();

        return builder;
    }
}
