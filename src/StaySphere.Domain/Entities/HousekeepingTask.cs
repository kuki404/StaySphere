using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

public class HousekeepingTask : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid RoomId { get; private set; }
    public Guid? AssignedToUserId { get; private set; }
    public DateOnly Date { get; private set; }
    public HousekeepingTaskType Type { get; private set; }
    public bool IsCompleted { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private HousekeepingTask()
    {
        // EF Core materialization constructor.
    }

    public static HousekeepingTask Create(
        Guid tenantId, Guid propertyId, Guid roomId, DateOnly date, HousekeepingTaskType type,
        Guid? assignedToUserId = null) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        PropertyId = propertyId,
        RoomId = roomId,
        Date = date,
        Type = type,
        AssignedToUserId = assignedToUserId,
        CreatedAtUtc = DateTime.UtcNow
    };

    public void Assign(Guid userId) => AssignedToUserId = userId;

    public void Complete()
    {
        if (IsCompleted)
        {
            throw new DomainException("This housekeeping task is already completed.");
        }

        IsCompleted = true;
        CompletedAtUtc = DateTime.UtcNow;
    }
}
