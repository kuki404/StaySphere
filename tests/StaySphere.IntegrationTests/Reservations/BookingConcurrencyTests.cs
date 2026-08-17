using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.IntegrationTests.Reservations;

/// <summary>
/// The headline proof for this whole project — see docs/adr/0001. Mirrors ShopSphere's
/// two-buyers-one-unit checkout race, but for a per-night inventory ledger instead of a single
/// product's stock count.
/// </summary>
[Collection("Integration")]
public class BookingConcurrencyTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task TwoConcurrentBookings_ForTheLastRoom_ExactlyOneSucceeds()
    {
        await factory.ResetDatabaseAsync();

        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(10));
        var checkOut = firstNight.AddDays(2);
        var ct = TestContext.Current.CancellationToken;

        // Exactly one room of this type left for both nights of the stay.
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 1, firstNight, nightCount: 2, ct);

        var requestA = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, firstNight, checkOut, RoomCount: 1,
            "Guest", "A", $"guest-a-{Guid.NewGuid():N}@test.local");
        var requestB = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, firstNight, checkOut, RoomCount: 1,
            "Guest", "B", $"guest-b-{Guid.NewGuid():N}@test.local");

        // Two genuinely concurrent requests over the same authenticated client, racing for the
        // same last room — Task.WhenAll fires both before either has a chance to complete.
        var taskA = fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", requestA, ct);
        var taskB = fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", requestB, ct);
        var responses = await Task.WhenAll(taskA, taskB);

        var statusCodes = responses.Select(r => r.StatusCode).OrderBy(s => s).ToList();
        statusCodes.ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var inventoryRows = await db.RoomTypeInventories.IgnoreQueryFilters()
            .Where(i => i.PropertyId == fixture.PropertyId && i.RoomTypeId == fixture.RoomTypeId
                        && i.Date >= firstNight && i.Date < checkOut)
            .ToListAsync(ct);

        inventoryRows.Count.ShouldBe(2);
        // The actual invariant this whole design exists to protect: Sold never exceeds Allotment,
        // on either night, no matter how the two requests interleaved.
        inventoryRows.ShouldAllBe(row => row.Sold == 1 && row.Sold <= row.Allotment);
    }

    [Fact]
    public async Task Booking_WhenOneNightOfARangeIsFull_LeavesOtherNightsUntouched()
    {
        // Multi-night atomicity: a 4-night booking where night 3 is already full must not
        // partially commit — nights 1, 2, and 4 must show no change at all.
        await factory.ResetDatabaseAsync();

        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(20));
        var checkOut = firstNight.AddDays(4);
        var ct = TestContext.Current.CancellationToken;

        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 5, firstNight, nightCount: 4, ct);

        // Fill night 3 (firstNight + 2) down to zero availability directly, simulating another
        // reservation having already taken it.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var thirdNightRow = await db.RoomTypeInventories.IgnoreQueryFilters().SingleAsync(
                i => i.PropertyId == fixture.PropertyId && i.Date == firstNight.AddDays(2), ct);
            thirdNightRow.Sell(5);
            await db.SaveChangesAsync(ct);
        }

        var request = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, firstNight, checkOut, RoomCount: 1,
            "Guest", "C", $"guest-c-{Guid.NewGuid():N}@test.local");

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", request, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var rows = await verifyDb.RoomTypeInventories.IgnoreQueryFilters()
            .Where(i => i.PropertyId == fixture.PropertyId && i.Date >= firstNight && i.Date < checkOut)
            .OrderBy(i => i.Date)
            .ToListAsync(ct);

        rows[0].Sold.ShouldBe(0); // night 1 — untouched
        rows[1].Sold.ShouldBe(0); // night 2 — untouched
        rows[2].Sold.ShouldBe(5); // night 3 — still exactly what we set up, not "5 + 1"
        rows[3].Sold.ShouldBe(0); // night 4 — untouched
    }

    [Fact]
    public async Task Booking_WithClientSuppliedPriceInFuture_IsIgnored_ServerComputesRealPrice()
    {
        // Price tampering: CreateReservationRequest has no price field at all — the server
        // computes it from RatePlan + RoomType every time. This test documents that contract by
        // asserting the returned price matches RatePlan.PriceFor(RoomType.BaseRate) exactly.
        await factory.ResetDatabaseAsync();

        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(30));
        var checkOut = firstNight.AddDays(1);
        var ct = TestContext.Current.CancellationToken;

        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, firstNight, nightCount: 1, ct);

        var request = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, firstNight, checkOut, RoomCount: 1,
            "Guest", "D", $"guest-d-{Guid.NewGuid():N}@test.local");

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", request, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        var reservation = await response.Content.ReadFromJsonAsync<ReservationDto>(ct);
        reservation!.Nights.Single().PriceAmount.ShouldBe(100m); // RoomType.BaseRate set in the fixture, modifier 1.0
    }
}
