using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;

namespace StaySphere.Domain.Entities;

public class FolioCharge
{
    public Guid Id { get; private set; }
    public Guid FolioId { get; private set; }
    public FolioChargeType Type { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public Money Amount { get; private set; }
    public DateTime PostedAtUtc { get; private set; }

    private FolioCharge()
    {
        // EF Core materialization constructor.
    }

    public static FolioCharge Create(Guid folioId, FolioChargeType type, string description, Money amount)
    {
        if (amount.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Charge amount must be positive.");
        }

        return new FolioCharge
        {
            Id = Guid.NewGuid(),
            FolioId = folioId,
            Type = type,
            Description = description,
            Amount = amount,
            PostedAtUtc = DateTime.UtcNow
        };
    }
}
