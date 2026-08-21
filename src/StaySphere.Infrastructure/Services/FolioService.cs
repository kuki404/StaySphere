using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;
using StaySphere.Infrastructure.Observability;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

public class FolioService(StaySphereDbContext db, IPaymentGateway gateway, ILogger<FolioService> logger) : IFolioService
{
    public async Task<Result<FolioDto>> GetByIdAsync(Guid folioId, CancellationToken ct = default)
    {
        var folio = await db.Folios.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folioId, ct);
        if (folio is null)
        {
            return Result<FolioDto>.Failure("Folio not found.", ResultErrorType.NotFound);
        }

        return Result<FolioDto>.Success(await BuildDtoAsync(folio, ct));
    }

    public async Task<Result<FolioDto>> GetByReservationIdAsync(Guid reservationId, CancellationToken ct = default)
    {
        var folio = await db.Folios.AsNoTracking().FirstOrDefaultAsync(f => f.ReservationId == reservationId, ct);
        if (folio is null)
        {
            return Result<FolioDto>.Failure("This reservation has no folio yet — it opens at check-in.", ResultErrorType.NotFound);
        }

        return Result<FolioDto>.Success(await BuildDtoAsync(folio, ct));
    }

    public async Task<Result<FolioChargeDto>> AddChargeAsync(AddChargeRequest request, CancellationToken ct = default)
    {
        if (!Enum.TryParse<FolioChargeType>(request.ChargeType, out var chargeType))
        {
            return Result<FolioChargeDto>.Failure("Invalid charge type.");
        }

        var folio = await db.Folios.FirstOrDefaultAsync(f => f.Id == request.FolioId, ct);
        if (folio is null)
        {
            return Result<FolioChargeDto>.Failure("Folio not found.", ResultErrorType.NotFound);
        }

        var currency = folio.Currency;
        FolioCharge charge;
        try
        {
            charge = folio.AddCharge(FolioCharge.Create(
                folio.Id, chargeType, request.Description, new Domain.Common.Money(request.Amount, currency)));
        }
        catch (DomainException ex)
        {
            return Result<FolioChargeDto>.Failure(ex.Message, ResultErrorType.Conflict);
        }

        db.FolioCharges.Add(charge);
        await db.SaveChangesAsync(ct);

        return Result<FolioChargeDto>.Success(new FolioChargeDto(
            charge.Id, charge.Type.ToString(), charge.Description, charge.Amount.Amount, charge.PostedAtUtc));
    }

    public async Task<Result<PaymentDto>> TakePaymentAsync(TakePaymentRequest request, string idempotencyKey, CancellationToken ct = default)
    {
        using var activity = ActivitySources.Payments.StartActivity("payments.take");
        activity?.SetTag("folio.id", request.FolioId);
        activity?.SetTag("payment.method", request.Method);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Result<PaymentDto>.Failure("An Idempotency-Key header is required.");
        }

        var folio = await db.Folios.FirstOrDefaultAsync(f => f.Id == request.FolioId, ct);
        if (folio is null)
        {
            return Result<PaymentDto>.Failure("Folio not found.", ResultErrorType.NotFound);
        }

        // Idempotent replay: a retried request with the same key returns the ORIGINAL result —
        // never a second charge — regardless of whether the first attempt succeeded or failed.
        var existing = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == folio.TenantId && p.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            return Result<PaymentDto>.Success(ToDto(existing));
        }

        if (!Enum.TryParse<PaymentMethod>(request.Method, out var method))
        {
            return Result<PaymentDto>.Failure("Invalid payment method.");
        }

        // The amount charged is Folio.Balance, computed here from the folio's own charges and
        // captured payments — TakePaymentRequest carries no amount field, so there is nothing for
        // a client to tamper with (see docs/adr/0003 and the Security table in the plan).
        var balance = await ComputeBalanceAsync(folio, ct);
        if (balance.Amount <= 0)
        {
            return Result<PaymentDto>.Failure("This folio has no outstanding balance to charge.", ResultErrorType.Conflict);
        }

        var payment = Payment.CreatePending(folio.TenantId, folio.Id, balance, method, idempotencyKey);
        db.Payments.Add(payment);

        GatewayResult gatewayResult;
        try
        {
            gatewayResult = await gateway.ChargeAsync(new ChargeRequest(balance.Amount, balance.Currency, request.CardNumber, idempotencyKey), ct);
        }
        catch (TimeoutException ex)
        {
            // Outcome unknown, not "failed" — but a Payment row still gets persisted under this
            // idempotency key so a client retry hits the replay path above instead of charging
            // again against an ambiguous first attempt.
            payment.MarkFailed($"timeout: {ex.Message}");
            await db.SaveChangesAsync(ct);
            logger.PaymentGatewayTimeout(request.FolioId, idempotencyKey);
            activity?.SetTag("outcome", "timeout");
            return Result<PaymentDto>.Failure("The payment gateway timed out. Please retry with the same request.", ResultErrorType.Conflict);
        }

        if (gatewayResult.Succeeded)
        {
            payment.MarkCaptured(gatewayResult.ProviderReference, gatewayResult.Last4, gatewayResult.Brand);
        }
        else
        {
            payment.MarkFailed(gatewayResult.ProviderReference);
        }

        await db.SaveChangesAsync(ct);

        if (gatewayResult.Succeeded)
        {
            logger.PaymentCaptured(payment.Id, request.FolioId, balance.Amount, balance.Currency);
            activity?.SetTag("outcome", "captured");
        }
        else
        {
            logger.PaymentDeclined(request.FolioId, gatewayResult.FailureReason ?? "unknown");
            activity?.SetTag("outcome", "declined");
        }

        return gatewayResult.Succeeded
            ? Result<PaymentDto>.Success(ToDto(payment))
            : Result<PaymentDto>.Failure(gatewayResult.FailureReason ?? "Payment failed.", ResultErrorType.Conflict);
    }

    public async Task<Result<PaymentDto>> RefundAsync(Guid paymentId, decimal amount, CancellationToken ct = default)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId, ct);
        if (payment is null)
        {
            return Result<PaymentDto>.Failure("Payment not found.", ResultErrorType.NotFound);
        }

        // Domain invariant (amount <= captured) is checked against the CURRENT tracked entity
        // before anything is sent to the gateway, so an invalid request never even reaches it —
        // but the entity is not mutated yet: Payment.Refund below runs again, for real, only
        // after the gateway confirms the money actually moved.
        if (payment.Status != PaymentStatus.Captured)
        {
            return Result<PaymentDto>.Failure("Only a captured payment can be refunded.", ResultErrorType.Conflict);
        }

        if (payment.RefundedAmount + new Domain.Common.Money(amount, payment.Amount.Currency) > payment.Amount)
        {
            return Result<PaymentDto>.Failure("Refund amount exceeds the captured payment amount.", ResultErrorType.Conflict);
        }

        GatewayResult gatewayResult;
        try
        {
            gatewayResult = await gateway.RefundAsync(payment.ProviderReference, amount, payment.Amount.Currency, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Outcome unknown — never mark the payment refunded on an ambiguous result.
            logger.LogError(ex, "Refund gateway call threw for payment {PaymentId}.", paymentId);
            return Result<PaymentDto>.Failure("The refund could not be processed. Please retry.", ResultErrorType.Conflict);
        }

        if (!gatewayResult.Succeeded)
        {
            logger.LogWarning(
                "Refund declined by gateway for payment {PaymentId}: {Reason}", paymentId, gatewayResult.FailureReason);
            return Result<PaymentDto>.Failure(gatewayResult.FailureReason ?? "The refund was declined.", ResultErrorType.Conflict);
        }

        // Only now — with the gateway's confirmation in hand — does the payment get marked
        // refunded. A failure or exception above returns before this line, so the payment's
        // recorded state always matches what actually happened at the gateway.
        try
        {
            payment.Refund(new Domain.Common.Money(amount, payment.Amount.Currency));
        }
        catch (DomainException ex)
        {
            return Result<PaymentDto>.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);

        return Result<PaymentDto>.Success(ToDto(payment));
    }

    private async Task<Domain.Common.Money> ComputeBalanceAsync(Folio folio, CancellationToken ct)
    {
        var totalCharges = await db.FolioCharges.AsNoTracking()
            .Where(c => c.FolioId == folio.Id)
            .SumAsync(c => c.Amount.Amount, ct);

        var totalCaptured = await db.Payments.AsNoTracking()
            .Where(p => p.FolioId == folio.Id && p.Status == PaymentStatus.Captured)
            .SumAsync(p => p.Amount.Amount, ct);

        return new Domain.Common.Money(totalCharges - totalCaptured, folio.Currency);
    }

    private async Task<FolioDto> BuildDtoAsync(Folio folio, CancellationToken ct)
    {
        var charges = await db.FolioCharges.AsNoTracking()
            .Where(c => c.FolioId == folio.Id)
            .Select(c => new FolioChargeDto(c.Id, c.Type.ToString(), c.Description, c.Amount.Amount, c.PostedAtUtc))
            .ToListAsync(ct);

        var totalCharges = charges.Sum(c => c.Amount);
        var totalPaid = await db.Payments.AsNoTracking()
            .Where(p => p.FolioId == folio.Id && p.Status == PaymentStatus.Captured)
            .SumAsync(p => p.Amount.Amount, ct);

        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.FolioId == folio.Id)
            .Select(p => new PaymentDto(
                p.Id, p.FolioId, p.Amount.Amount, p.Amount.Currency, p.Method.ToString(),
                p.Status.ToString(), p.Last4, p.Brand, p.RefundedAmount.Amount))
            .ToListAsync(ct);

        var propertyId = await db.Reservations.AsNoTracking()
            .Where(r => r.Id == folio.ReservationId).Select(r => r.PropertyId).FirstAsync(ct);

        return new FolioDto(
            folio.Id, folio.ReservationId, propertyId, folio.Currency, folio.IsClosed,
            totalCharges, totalPaid, totalCharges - totalPaid, charges, payments);
    }

    private static PaymentDto ToDto(Payment payment) => new(
        payment.Id, payment.FolioId, payment.Amount.Amount, payment.Amount.Currency, payment.Method.ToString(),
        payment.Status.ToString(), payment.Last4, payment.Brand, payment.RefundedAmount.Amount);
}
