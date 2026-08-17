using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace StaySphere.Api.Extensions;

public static class AddRateLimitingExtensions
{
    public static WebApplicationBuilder AddRateLimiting(this WebApplicationBuilder builder)
    {
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Configurable so integration tests can raise the limit instead of tripping over it —
            // BookIt/TaskFlow/ShopSphere's pattern.
            var authPermitLimit = builder.Configuration.GetValue("RateLimiting:Auth:PermitLimit", 5);
            options.AddFixedWindowLimiter("auth", limiter =>
            {
                limiter.PermitLimit = authPermitLimit;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
            });

            var paymentsPermitLimit = builder.Configuration.GetValue("RateLimiting:Payments:PermitLimit", 10);
            options.AddFixedWindowLimiter("payments", limiter =>
            {
                limiter.PermitLimit = paymentsPermitLimit;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
            });

            var globalPermitLimit = builder.Configuration.GetValue("RateLimiting:Global:PermitLimit", 200);
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = globalPermitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        return builder;
    }
}
