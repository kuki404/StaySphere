using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

/// <summary>Links an ApplicationUser (Infrastructure/Identity) to a Property for scheduling/payroll purposes.</summary>
public class Employee : IHasTenant, ISoftDeletable
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid UserId { get; private set; }
    public string Position { get; private set; } = string.Empty;
    public Money HourlyRate { get; private set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Employee()
    {
        // EF Core materialization constructor.
    }

    public static Employee Create(Guid tenantId, Guid propertyId, Guid userId, string position, Money hourlyRate)
    {
        if (string.IsNullOrWhiteSpace(position))
        {
            throw new ArgumentException("Position is required.", nameof(position));
        }

        if (hourlyRate.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hourlyRate), "Hourly rate must be positive.");
        }

        return new Employee
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            UserId = userId,
            Position = position.Trim(),
            HourlyRate = hourlyRate,
            CreatedAtUtc = DateTime.UtcNow
        };
    }
}
