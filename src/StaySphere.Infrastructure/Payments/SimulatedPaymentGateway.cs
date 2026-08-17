using StaySphere.Application.Abstractions;

namespace StaySphere.Infrastructure.Payments;

/// <summary>
/// Deterministic outcomes keyed off well-known test card numbers (the same convention Stripe's
/// own test mode uses), so decline and timeout paths are testable offline without any network
/// dependency — see docs/adr/0003. Never sees, stores, or logs a real PAN; the number is used only
/// to pick an outcome and derive a display Last4/Brand for this call.
/// </summary>
public class SimulatedPaymentGateway : IPaymentGateway
{
    private const string DeclinedCard = "4000000000000002";
    private const string TimeoutCard = "4000000000000119";

    public Task<GatewayResult> ChargeAsync(ChargeRequest request, CancellationToken ct = default)
    {
        var digitsOnly = new string(request.CardNumber.Where(char.IsDigit).ToArray());
        var last4 = digitsOnly.Length >= 4 ? digitsOnly[^4..] : digitsOnly;
        var brand = digitsOnly.StartsWith('4') ? "Visa" : digitsOnly.StartsWith('5') ? "Mastercard" : "Card";

        if (digitsOnly == TimeoutCard)
        {
            throw new TimeoutException("Simulated gateway timeout — the test card requested this outcome.");
        }

        if (digitsOnly == DeclinedCard)
        {
            return Task.FromResult(new GatewayResult(false, $"sim_decline_{Guid.NewGuid():N}", last4, brand, "Card declined."));
        }

        return Task.FromResult(new GatewayResult(true, $"sim_charge_{Guid.NewGuid():N}", last4, brand, null));
    }

    public Task<GatewayResult> RefundAsync(string providerReference, decimal amount, string currency, CancellationToken ct = default) =>
        Task.FromResult(new GatewayResult(true, $"sim_refund_{Guid.NewGuid():N}", null, null, null));
}
