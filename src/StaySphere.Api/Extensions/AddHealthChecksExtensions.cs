using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Api.Extensions;

public static class AddHealthChecksExtensions
{
    public static WebApplicationBuilder AddAppHealthChecks(this WebApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks()
            .AddDbContextCheck<StaySphereDbContext>(name: "database", tags: ["ready"]);

        return builder;
    }

    /// <summary>
    /// Liveness ("is this process running") never checks the database — a transient DB blip would
    /// otherwise restart a perfectly healthy process. Readiness runs every check, including the DB.
    /// </summary>
    public static WebApplication MapAppHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks("/health/alive", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

        return app;
    }
}
