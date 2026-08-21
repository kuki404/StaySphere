using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Payments;

[Collection("Integration")]
public class PaymentFlowTests(StaySphereWebApplicationFactory factory)
{
    private const string ValidTestCard = "4242424242424242";
    private const string DeclinedTestCard = "4000000000000002";

    /// <summary>Books, confirms, and checks in a reservation — the folio only exists after check-in, per docs/adr and Phase 2's domain design.</summary>
    private static async Task<Guid> CreateCheckedInReservationAndGetFolioAsync(
        ReservationTestFixture.Context fixture, DateOnly checkIn, DateOnly checkOut, CancellationToken ct)
    {
        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkOut, RoomCount: 1,
            "Guest", "Payer", $"guest-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.EnsureSuccessStatusCode();
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);
        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation.Id}/check-in", null, ct);

        return reservation.Id;
    }

    private async Task<Guid> GetFolioIdAsync(Guid reservationId, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        return (await db.Folios.IgnoreQueryFilters().FirstAsync(f => f.ReservationId == reservationId, ct)).Id;
    }

    [Fact]
    public async Task CheckIn_OpensFolio_CheckOut_ClosesIt()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        var folioResponse = await fixture.AuthenticatedClient.GetFromJsonAsync<FolioDto>($"/api/folios/{folioId}", ct);
        folioResponse!.IsClosed.ShouldBeFalse();

        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservationId}/check-out", null, ct);

        var folioAfterCheckout = await fixture.AuthenticatedClient.GetFromJsonAsync<FolioDto>($"/api/folios/{folioId}", ct);
        folioAfterCheckout!.IsClosed.ShouldBeTrue();
    }

    [Fact]
    public async Task TakePayment_ChargesExactlyTheFolioBalance_NeverAClientSuppliedAmount()
    {
        // TakePaymentRequest has no amount field at all — there is nothing for a client to
        // tamper with. This test documents that contract: the captured Payment.Amount always
        // equals the server-computed balance (charges - already-captured payments).
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);
        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "CityTax", "City tax", 5m), ct);

        var payRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/folios/{folioId}/payments")
        {
            Content = JsonContent.Create(new TakePaymentRequest(folioId, "Card", ValidTestCard))
        };
        payRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var payResponse = await fixture.AuthenticatedClient.SendAsync(payRequest, ct);
        payResponse.StatusCode.ShouldBe(HttpStatusCode.Created);

        var payment = await payResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);
        payment!.Amount.ShouldBe(105m); // 100 + 5, computed server-side — never anything the client sent
        payment.Status.ShouldBe(nameof(PaymentStatus.Captured));
    }

    [Fact]
    public async Task TakePayment_TwiceWithSameIdempotencyKey_CreatesOnlyOnePaymentRow()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "RoomNight", "Night 1", 80m), ct);

        var idempotencyKey = Guid.NewGuid().ToString();

        async Task<HttpResponseMessage> SendPaymentAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/folios/{folioId}/payments")
            {
                Content = JsonContent.Create(new TakePaymentRequest(folioId, "Card", ValidTestCard))
            };
            request.Headers.Add("Idempotency-Key", idempotencyKey);
            return await fixture.AuthenticatedClient.SendAsync(request, ct);
        }

        var firstResponse = await SendPaymentAsync();
        var secondResponse = await SendPaymentAsync();

        firstResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        secondResponse.StatusCode.ShouldBe(HttpStatusCode.Created);

        var firstPayment = await firstResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);
        var secondPayment = await secondResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);
        firstPayment!.Id.ShouldBe(secondPayment!.Id); // same replayed result, not a new Payment

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var paymentCount = await db.Payments.IgnoreQueryFilters().CountAsync(p => p.FolioId == folioId, ct);
        paymentCount.ShouldBe(1);
    }

    [Fact]
    public async Task TakePayment_WithDeclinedTestCard_ReturnsConflict_AndFolioBalanceUnchanged()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/folios/{folioId}/payments")
        {
            Content = JsonContent.Create(new TakePaymentRequest(folioId, "Card", DeclinedTestCard))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await fixture.AuthenticatedClient.SendAsync(request, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var folio = await fixture.AuthenticatedClient.GetFromJsonAsync<FolioDto>($"/api/folios/{folioId}", ct);
        folio!.Balance.ShouldBe(100m); // still fully owed — a declined charge captures nothing
        folio.TotalPaid.ShouldBe(0m);
    }

    [Fact]
    public async Task Refund_ExceedingCapturedAmount_ReturnsConflict()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        // Refunds require Accountant minimum (see PaymentsEndpoints.Refund) — Receptionist, the
        // fixture's default role, is one tier below that.
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, StaffRole.Accountant, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "RoomNight", "Night 1", 50m), ct);

        var payRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/folios/{folioId}/payments")
        {
            Content = JsonContent.Create(new TakePaymentRequest(folioId, "Card", ValidTestCard))
        };
        payRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var payResponse = await fixture.AuthenticatedClient.SendAsync(payRequest, ct);
        var payment = await payResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);

        var refundResponse = await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/payments/{payment!.Id}/refund", new RefundRequest(999m), ct);

        refundResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Refund_WithinCapturedAmount_Succeeds_AndShowsUpOnTheFolio()
    {
        // Backs the new refund action on the reservation detail page: the payment must appear in
        // FolioDto.Payments (added alongside this UI so the client has something to refund
        // against), and a partial refund must be reflected in PaymentDto.RefundedAmount.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 2, StaffRole.Accountant, ct);

        var reservationId = await CreateCheckedInReservationAndGetFolioAsync(fixture, checkIn, checkIn.AddDays(1), ct);
        var folioId = await GetFolioIdAsync(reservationId, ct);

        await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/{folioId}/charges", new AddChargeRequest(folioId, "RoomNight", "Night 1", 100m), ct);

        var payRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/folios/{folioId}/payments")
        {
            Content = JsonContent.Create(new TakePaymentRequest(folioId, "Card", ValidTestCard))
        };
        payRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var payResponse = await fixture.AuthenticatedClient.SendAsync(payRequest, ct);
        var payment = await payResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);

        var folioBeforeRefund = await fixture.AuthenticatedClient.GetFromJsonAsync<FolioDto>($"/api/folios/{folioId}", ct);
        folioBeforeRefund!.Payments.ShouldHaveSingleItem();
        folioBeforeRefund.Payments[0].Id.ShouldBe(payment!.Id);

        var refundResponse = await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/folios/payments/{payment.Id}/refund", new RefundRequest(40m), ct);
        refundResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var refunded = await refundResponse.Content.ReadFromJsonAsync<PaymentDto>(ct);
        refunded!.RefundedAmount.ShouldBe(40m);

        var folioAfterRefund = await fixture.AuthenticatedClient.GetFromJsonAsync<FolioDto>($"/api/folios/{folioId}", ct);
        folioAfterRefund!.Payments.Single(p => p.Id == payment.Id).RefundedAmount.ShouldBe(40m);
    }
}
