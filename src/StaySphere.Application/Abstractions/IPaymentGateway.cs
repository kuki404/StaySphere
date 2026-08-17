namespace StaySphere.Application.Abstractions;

public record ChargeRequest(decimal Amount, string Currency, string CardNumber, string IdempotencyKey);

public record GatewayResult(bool Succeeded, string ProviderReference, string? Last4, string? Brand, string? FailureReason);

/// <summary>
/// Provider-shaped so a real Stripe/Adyen adapter could sit behind the same contract without
/// touching any calling code — see docs/adr/0003. CardNumber is never persisted anywhere past this
/// call; only Last4/Brand, computed here, ever reach the Payment entity.
/// </summary>
public interface IPaymentGateway
{
    Task<GatewayResult> ChargeAsync(ChargeRequest request, CancellationToken ct = default);

    Task<GatewayResult> RefundAsync(string providerReference, decimal amount, string currency, CancellationToken ct = default);
}
