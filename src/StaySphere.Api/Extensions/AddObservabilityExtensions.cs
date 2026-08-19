using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StaySphere.Infrastructure.Observability;

namespace StaySphere.Api.Extensions;

/// <summary>
/// Traces, metrics, and structured logs via OpenTelemetry, exported over OTLP when an endpoint is
/// configured (e.g. an Aspire/Grafana/Jaeger collector) — see docs/adr on why StaySphere adds this
/// where BookIt/TaskFlow/ShopSphere have none. With no OTLP endpoint set, the SDK still runs (so
/// custom spans and metrics work locally) but exports nothing, which keeps `docker compose up`
/// fully offline without an extra collector container to run.
/// </summary>
public static class AddObservabilityExtensions
{
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var otelBuilder = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(builder.Environment.ApplicationName))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation())
            .WithTracing(tracing => tracing
                .AddSource(ActivitySources.Reservations.Name)
                .AddSource(ActivitySources.Payments.Name)
                .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                    // Health checks poll every few seconds and add nothing but trace-volume noise.
                    !context.Request.Path.StartsWithSegments("/health/alive") &&
                    !context.Request.Path.StartsWithSegments("/health/ready"))
                .AddHttpClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation())
            .WithLogging();

        // Only registers OTLP exporters when a collector endpoint is actually configured (e.g. an
        // Aspire dashboard or Grafana/Jaeger stack) — the standard OTEL_EXPORTER_OTLP_ENDPOINT env
        // var. With none set, the SDK still runs entirely in-process (so custom spans/metrics work
        // and could be unit-tested), it just exports nothing — no exporter means no periodic
        // connection-refused noise in the logs, and `docker compose up` stays fully offline with no
        // extra collector container required.
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT")))
        {
            otelBuilder.UseOtlpExporter();
        }

        return builder;
    }
}
