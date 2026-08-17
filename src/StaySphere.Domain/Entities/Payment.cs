using StaySphere.Domain.Common;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// A payment against a Folio. Deliberately holds no card data — see docs/adr/0003. ProviderReference
/// identifies the transaction with IPaymentGateway; Last4/Brand are display-only, never enough to
/// replay a charge. IdempotencyKey + a unique index on (TenantId, IdempotencyKey) is what makes a
/// retried checkout return the original result instead of charging twice.
/// </summary>
public class Payment : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid FolioId { get; private set; }
    public Money Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public PaymentStatus Status { get; private set; }
    public string ProviderReference { get; private set; } = string.Empty;
    public string? Last4 { get; private set; }
    public string? Brand { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public Money RefundedAmount { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private Payment()
    {
        // EF Core materialization constructor.
    }

    public static Payment CreatePending(
        Guid tenantId, Guid folioId, Money amount, PaymentMethod method, string idempotencyKey)
    {
        if (amount.Amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be positive.");
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new ArgumentException("An idempotency key is required.", nameof(idempotencyKey));
        }

        return new Payment
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            FolioId = folioId,
            Amount = amount,
            Method = method,
            Status = PaymentStatus.Pending,
            IdempotencyKey = idempotencyKey,
            RefundedAmount = Money.Zero(amount.Currency),
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void MarkCaptured(string providerReference, string? last4, string? brand)
    {
        if (Status is not (PaymentStatus.Pending or PaymentStatus.Authorized))
        {
            throw new DomainException($"Cannot capture a payment in '{Status}' status.");
        }

        Status = PaymentStatus.Captured;
        ProviderReference = providerReference;
        Last4 = last4;
        Brand = brand;
    }

    public void MarkFailed(string providerReference)
    {
        if (Status is not (PaymentStatus.Pending or PaymentStatus.Authorized))
        {
            throw new DomainException($"Cannot fail a payment in '{Status}' status.");
        }

        Status = PaymentStatus.Failed;
        ProviderReference = providerReference;
    }

    /// <summary>A refund can never exceed what was actually captured — the invariant this method exists to enforce.</summary>
    public void Refund(Money amount)
    {
        if (Status != PaymentStatus.Captured)
        {
            throw new DomainException("Only a captured payment can be refunded.");
        }

        var totalRefunded = RefundedAmount + amount;
        if (totalRefunded > Amount)
        {
            throw new DomainException("Refund amount exceeds the captured payment amount.");
        }

        RefundedAmount = totalRefunded;
        if (RefundedAmount.Amount == Amount.Amount)
        {
            Status = PaymentStatus.Refunded;
        }
    }
}
