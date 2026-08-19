using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IFolioService
{
    Task<Result<FolioDto>> GetByIdAsync(Guid folioId, CancellationToken ct = default);

    /// <summary>Returns NotFound when the reservation hasn't checked in yet — the folio only exists from check-in onward (see ReservationService.CheckInAsync).</summary>
    Task<Result<FolioDto>> GetByReservationIdAsync(Guid reservationId, CancellationToken ct = default);

    Task<Result<FolioChargeDto>> AddChargeAsync(AddChargeRequest request, CancellationToken ct = default);

    /// <summary>
    /// The amount charged is always Folio.Balance computed server-side — TakePaymentRequest has no
    /// amount field for a client to influence. A replay of the same idempotencyKey returns the
    /// original stored Payment instead of charging again.
    /// </summary>
    Task<Result<PaymentDto>> TakePaymentAsync(TakePaymentRequest request, string idempotencyKey, CancellationToken ct = default);

    /// <summary>Rejects a refund that would exceed what was actually captured — Payment.Refund's domain invariant, enforced here at the boundary.</summary>
    Task<Result<PaymentDto>> RefundAsync(Guid paymentId, decimal amount, CancellationToken ct = default);
}
