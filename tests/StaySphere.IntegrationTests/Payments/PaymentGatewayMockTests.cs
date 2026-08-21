using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using StaySphere.Application.Abstractions;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;
using StaySphere.Infrastructure.Services;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Payments;

/// <summary>Deterministic stand-in for the real HttpContext-backed provider — see the class doc below for why.</summary>
file sealed class FixedTenantProvider(Guid tenantId) : ICurrentTenantProvider
{
    public Guid? TenantId => tenantId;
}

/// <summary>
/// Narrow, deliberate mocking of IPaymentGateway — the one true external boundary in the payment
/// path — while everything else (StaySphereDbContext, the folio/payment rows it reads and writes)
/// stays real, against the same Testcontainers-backed SQL Server this project uses everywhere
/// else. Never mock DbContext/DbSet/IQueryable: see the Mocking section of the dotnet-testing
/// skill. FolioService is constructed directly here rather than reached through the registered
/// SimulatedPaymentGateway singleton, specifically so RefundAsync's failure and exception paths —
/// which SimulatedPaymentGateway can never produce — become testable at all.
/// </summary>
[Collection("Integration")]
public class PaymentGatewayMockTests(StaySphereWebApplicationFactory factory)
{
    private const string ValidTestCard = "4242424242424242";

    /// <summary>
    /// FolioService normally reads through StaySphereDbContext's ambient tenant query filter,
    /// resolved per-request from the JWT (see CurrentTenantProvider). These tests call
    /// FolioService directly rather than through HTTP, so there is no HttpContext for that
    /// provider to read from. A fresh StaySphereDbContext is built here against the same
    /// DbContextOptions (same connection, same model) the DI-registered one uses, but wired to a
    /// FixedTenantProvider pinned to the fixture's own tenant — exactly what the real request
    /// pipeline would have resolved for these calls.
    /// </summary>
    private async Task<(FolioService Service, IPaymentGateway Gateway, Guid FolioId, StaySphereDbContext Db, IServiceScope Scope)> CreateServiceWithFolioAsync(
        DateOnly checkIn, CancellationToken ct)
    {
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, StaffRole.Accountant, ct);

        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Guest", "Payer", $"guest-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.EnsureSuccessStatusCode();
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);
        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation.Id}/check-in", null, ct);

        // Deliberately not disposed here: it backs the internal EF Core service provider that
        // DbContextOptions below is resolved from, and tenantScopedDb keeps using it for its whole
        // lifetime. It's disposed once, together with tenantScopedDb, by the caller's `await using`.
        var lookupScope = factory.Services.CreateScope();
        var lookupDb = lookupScope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var folioId = (await lookupDb.Folios.IgnoreQueryFilters().FirstAsync(f => f.ReservationId == reservation.Id, ct)).Id;

        var options = lookupScope.ServiceProvider.GetRequiredService<DbContextOptions<StaySphereDbContext>>();
        var tenantScopedDb = new StaySphereDbContext(options, new FixedTenantProvider(fixture.TenantId));
        var logger = factory.Services.GetRequiredService<ILogger<FolioService>>();
        var gateway = Substitute.For<IPaymentGateway>();
        var service = new FolioService(tenantScopedDb, gateway, logger);

        return (service, gateway, folioId, tenantScopedDb, lookupScope);
    }

    [Fact]
    public async Task TakePayment_ChargesTheServerComputedBalance_NotAnyClientSuppliedAmount()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var (service, gateway, folioId, db, scope) = await CreateServiceWithFolioAsync(checkIn, ct);
        await using var _ = db;
        using var __ = scope;

        await service.AddChargeAsync(new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);
        await service.AddChargeAsync(new AddChargeRequest(folioId, "CityTax", "City tax", 5m), ct);

        gateway.ChargeAsync(Arg.Any<ChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_ref_1", "4242", "Visa", null));

        var idempotencyKey = Guid.NewGuid().ToString();
        var result = await service.TakePaymentAsync(new TakePaymentRequest(folioId, "Card", ValidTestCard), idempotencyKey, ct);

        result.Succeeded.ShouldBeTrue(result.Error);

        // Assert on the ACTUAL argument the gateway received — 105 (100 + 5) computed server-side
        // from the folio's own charges, never a value a caller could have supplied (TakePaymentRequest
        // has no amount field at all).
        await gateway.Received(1).ChargeAsync(
            Arg.Is<ChargeRequest>(r => r.Amount == 105m && r.Currency == "EUR"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TakePayment_PassesTheIdempotencyKeyThroughToTheGatewayUnchanged()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var (service, gateway, folioId, db, scope) = await CreateServiceWithFolioAsync(checkIn, ct);
        await using var _ = db;
        using var __ = scope;

        await service.AddChargeAsync(new AddChargeRequest(folioId, "RoomNight", "Night 1", 60m), ct);

        gateway.ChargeAsync(Arg.Any<ChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_ref_2", "4242", "Visa", null));

        var idempotencyKey = $"idem-{Guid.NewGuid():N}";
        var result = await service.TakePaymentAsync(new TakePaymentRequest(folioId, "Card", ValidTestCard), idempotencyKey, ct);
        result.Succeeded.ShouldBeTrue(result.Error);

        await gateway.Received(1).ChargeAsync(
            Arg.Is<ChargeRequest>(r => r.IdempotencyKey == idempotencyKey), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refund_WhenTheGatewayDeclinesIt_DoesNotMarkThePaymentRefunded_AndReturnsAnError()
    {
        // THE key case: SimulatedPaymentGateway.RefundAsync always succeeds today, so this path is
        // otherwise untestable. A declined refund must never be recorded as if it happened.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var (service, gateway, folioId, db, scope) = await CreateServiceWithFolioAsync(checkIn, ct);
        await using var _ = db;
        using var __ = scope;

        await service.AddChargeAsync(new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);

        gateway.ChargeAsync(Arg.Any<ChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_ref_3", "4242", "Visa", null));
        var chargeResult = await service.TakePaymentAsync(
            new TakePaymentRequest(folioId, "Card", ValidTestCard), Guid.NewGuid().ToString(), ct);
        chargeResult.Succeeded.ShouldBeTrue(chargeResult.Error);
        var paymentId = chargeResult.Value!.Id;

        gateway.RefundAsync(Arg.Any<string>(), Arg.Any<decimal>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(false, "gw_ref_3", null, null, "Issuer rejected the refund."));

        var refundResult = await service.RefundAsync(paymentId, 100m, ct);

        refundResult.Succeeded.ShouldBeFalse();

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var payment = await verifyDb.Payments.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == paymentId, ct);
        payment.Status.ShouldBe(PaymentStatus.Captured); // never flipped to Refunded on a declined gateway call
        payment.RefundedAmount.Amount.ShouldBe(0m);
    }

    [Fact]
    public async Task Refund_WhenTheGatewayThrows_DoesNotMarkThePaymentRefunded_AndReturnsAnError()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var (service, gateway, folioId, db, scope) = await CreateServiceWithFolioAsync(checkIn, ct);
        await using var _ = db;
        using var __ = scope;

        await service.AddChargeAsync(new AddChargeRequest(folioId, "RoomNight", "Night 1", 75m), ct);

        gateway.ChargeAsync(Arg.Any<ChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_ref_4", "4242", "Visa", null));
        var chargeResult = await service.TakePaymentAsync(
            new TakePaymentRequest(folioId, "Card", ValidTestCard), Guid.NewGuid().ToString(), ct);
        chargeResult.Succeeded.ShouldBeTrue(chargeResult.Error);
        var paymentId = chargeResult.Value!.Id;

        gateway.RefundAsync(Arg.Any<string>(), Arg.Any<decimal>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<GatewayResult>(_ => throw new TimeoutException("Simulated gateway outage."));

        var refundResult = await service.RefundAsync(paymentId, 75m, ct);

        refundResult.Succeeded.ShouldBeFalse();

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var payment = await verifyDb.Payments.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == paymentId, ct);
        payment.Status.ShouldBe(PaymentStatus.Captured); // ambiguous outcome — must not be recorded as refunded
        payment.RefundedAmount.Amount.ShouldBe(0m);
    }

    [Fact]
    public async Task Refund_WhenTheGatewaySucceeds_MarksThePaymentRefunded()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        var (service, gateway, folioId, db, scope) = await CreateServiceWithFolioAsync(checkIn, ct);
        await using var _ = db;
        using var __ = scope;

        await service.AddChargeAsync(new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);

        gateway.ChargeAsync(Arg.Any<ChargeRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_ref_5", "4242", "Visa", null));
        var chargeResult = await service.TakePaymentAsync(
            new TakePaymentRequest(folioId, "Card", ValidTestCard), Guid.NewGuid().ToString(), ct);
        chargeResult.Succeeded.ShouldBeTrue(chargeResult.Error);
        var paymentId = chargeResult.Value!.Id;

        gateway.RefundAsync(Arg.Any<string>(), Arg.Any<decimal>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new GatewayResult(true, "gw_refund_1", null, null, null));

        var refundResult = await service.RefundAsync(paymentId, 100m, ct);

        refundResult.Succeeded.ShouldBeTrue(refundResult.Error);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var payment = await verifyDb.Payments.IgnoreQueryFilters().AsNoTracking().FirstAsync(p => p.Id == paymentId, ct);
        payment.Status.ShouldBe(PaymentStatus.Refunded);
        payment.RefundedAmount.Amount.ShouldBe(100m);
    }
}
