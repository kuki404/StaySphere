using System.Diagnostics;

namespace StaySphere.Infrastructure.Observability;

/// <summary>
/// Custom spans around the two operations worth tracing individually beyond what ASP.NET Core's
/// own instrumentation already captures: the inventory-ledger write (the flagship concurrency
/// path) and payment capture. Each source must also be registered via AddSource in
/// AddObservabilityExtensions — a span from an unregistered source is created but never exported.
/// </summary>
public static class ActivitySources
{
    public static readonly ActivitySource Reservations = new("StaySphere.Reservations");
    public static readonly ActivitySource Payments = new("StaySphere.Payments");
}
