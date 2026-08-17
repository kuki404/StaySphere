namespace StaySphere.Domain.Common;

/// <summary>
/// Entities that are never physically deleted (RoomType, RatePlan, Employee — anything a
/// historical Reservation/Payment/TimeEntry might still reference). The interceptor rewrites a
/// tracked delete into a flag-set update; a query filter hides IsDeleted rows from normal reads.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAtUtc { get; set; }
}
