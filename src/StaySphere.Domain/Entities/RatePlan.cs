using StaySphere.Domain.Common;

namespace StaySphere.Domain.Entities;

public class RatePlan : IHasTenant, ISoftDeletable
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PropertyId { get; private set; }
    public Guid RoomTypeId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsRefundable { get; private set; }

    /// <summary>Hours before check-in beyond which a refundable plan can no longer be cancelled for free.</summary>
    public int CancellationWindowHours { get; private set; }

    /// <summary>Multiplier applied to RoomType.BaseRate to get this plan's nightly price (e.g. 0.9 for a non-refundable discount).</summary>
    public decimal PriceModifier { get; private set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RatePlan()
    {
        // EF Core materialization constructor.
    }

    public static RatePlan Create(
        Guid tenantId, Guid propertyId, Guid roomTypeId, string name, bool isRefundable,
        int cancellationWindowHours, decimal priceModifier)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Rate plan name is required.", nameof(name));
        }

        if (priceModifier <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(priceModifier), "Price modifier must be positive.");
        }

        return new RatePlan
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            PropertyId = propertyId,
            RoomTypeId = roomTypeId,
            Name = name.Trim(),
            IsRefundable = isRefundable,
            CancellationWindowHours = isRefundable ? cancellationWindowHours : 0,
            PriceModifier = priceModifier,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public Money PriceFor(Money baseRate) => new(Math.Round(baseRate.Amount * PriceModifier, 2), baseRate.Currency);
}
