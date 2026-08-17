namespace StaySphere.Domain.Common;

/// <summary>
/// Entities stamped automatically by AuditableSaveChangesInterceptor (Infrastructure) on every
/// insert/update — never set by hand in a service or endpoint.
/// </summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }
    string? CreatedBy { get; set; }
    DateTime? UpdatedAtUtc { get; set; }
    string? UpdatedBy { get; set; }
}
