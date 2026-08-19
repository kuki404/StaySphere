using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface INightAuditService
{
    /// <summary>
    /// Runs the night audit for one property's current business date: posts tonight's room charge
    /// to every open folio, flags no-show reservations, and advances the business date. Idempotent
    /// per (PropertyId, BusinessDate) — a second call for a date already audited returns
    /// AlreadyRun=true and performs no further writes, rather than double-posting charges.
    /// </summary>
    Task<Result<NightAuditResultDto>> RunForPropertyAsync(Guid propertyId, CancellationToken ct = default);
}
