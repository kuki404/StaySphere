using StaySphere.Domain.Common;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

public class RoomType : IHasTenant, ISoftDeletable
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public int MaxOccupancy { get; private set; }
    public Money BaseRate { get; private set; }
    public string Amenities { get; private set; } = string.Empty;

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RoomType()
    {
        // EF Core materialization constructor.
    }

    public static RoomType Create(
        Guid tenantId, Guid propertyId, string name, string description, int maxOccupancy,
        Money baseRate, string amenities = "")
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Room type name is required.", nameof(name));
        }

        if (maxOccupancy <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxOccupancy), "Max occupancy must be positive.");
        }

        return new RoomType
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            Name = name.Trim(),
            Description = description,
            MaxOccupancy = maxOccupancy,
            BaseRate = baseRate,
            Amenities = amenities,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void UpdateBaseRate(Money newRate)
    {
        if (newRate.Amount <= 0)
        {
            throw new DomainException("Base rate must be positive.");
        }

        BaseRate = newRate;
    }
}
