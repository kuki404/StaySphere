using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

public record AddChargeRequest(
    [Required] Guid FolioId, [Required] string ChargeType,
    [Required, StringLength(500, MinimumLength = 1)] string Description, [Range(0.01, 100_000)] decimal Amount);

public record FolioChargeDto(Guid Id, string ChargeType, string Description, decimal Amount, DateTime PostedAtUtc);

public record FolioDto(
    Guid Id, Guid ReservationId, Guid PropertyId, string Currency, bool IsClosed, decimal TotalCharges,
    decimal TotalPaid, decimal Balance, IReadOnlyList<FolioChargeDto> Charges, IReadOnlyList<PaymentDto> Payments);

/// <summary>
/// Total is deliberately absent — the server computes what's owed from the Folio itself
/// (TotalCharges - already-captured payments), never from anything the client supplies. See
/// docs/adr/0003 and the Security table in the plan: price/amount tampering is prevented by not
/// giving the client a field to tamper with, not by validating one.
/// </summary>
public record TakePaymentRequest(
    [Required] Guid FolioId, [Required] string Method,
    [Required, CreditCard] string CardNumber);

public record PaymentDto(
    Guid Id, Guid FolioId, decimal Amount, string Currency, string Method, string Status,
    string? Last4, string? Brand, decimal RefundedAmount);

public record RefundRequest([Range(0.01, 100_000)] decimal Amount);
