using StaySphere.Domain.Common;
using StaySphere.Domain.Exceptions;

namespace StaySphere.Domain.Entities;

/// <summary>
/// The guest's running bill for one Reservation, opened at check-in and closed at check-out.
/// Balance is computed, never stored, so it can never drift from its charges/payments — see
/// FolioService for the invariant unit test: Balance == sum(charges) - sum(captured payments).
/// </summary>
public class Folio : IHasTenant
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ReservationId { get; private set; }
    public string Currency { get; private set; } = "EUR";
    public bool IsClosed { get; private set; }
    public DateTime OpenedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }

    private readonly List<FolioCharge> charges = [];
    public IReadOnlyList<FolioCharge> Charges => charges;

    private Folio()
    {
        // EF Core materialization constructor.
    }

    public static Folio Open(Guid tenantId, Guid reservationId, string currency) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        ReservationId = reservationId,
        Currency = currency.ToUpperInvariant(),
        OpenedAtUtc = DateTime.UtcNow
    };

    public FolioCharge AddCharge(FolioCharge charge)
    {
        if (IsClosed)
        {
            throw new DomainException("Cannot add a charge to a closed folio.");
        }

        charges.Add(charge);
        return charge;
    }

    /// <summary>Sum of every charge on the folio, in the folio's currency.</summary>
    public Money TotalCharges() =>
        charges.Aggregate(Money.Zero(Currency), (total, charge) => total + charge.Amount);

    public void Close()
    {
        if (IsClosed)
        {
            throw new DomainException("This folio is already closed.");
        }

        IsClosed = true;
        ClosedAtUtc = DateTime.UtcNow;
    }
}
