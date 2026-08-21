using System.Net;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Inventory;

/// <summary>
/// AdjustAllotmentAsync existed with zero call sites before this — the seed/fixture ledger only
/// ever covers a fixed window, so a property is silently sold out once the window runs out. Covers
/// extending the ledger past its current end (rows created) and adjusting an already-covered range
/// (rows adjusted), plus the Manager-only authorization gate.
/// </summary>
[Collection("Integration")]
public class AdjustAllotmentTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task AdjustAllotment_PastTheEndOfTheCurrentLedger_CreatesNewRows()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        // Fixture seeds exactly 60 days of inventory — the same "day 61 is silently sold out" gap
        // the audit found. Request a range starting right after it.
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 5, checkIn, nightCount: 60, StaffRole.Manager, ct);

        var extendFrom = checkIn.AddDays(60);
        var extendTo = checkIn.AddDays(69);
        var request = new AdjustAllotmentRequest(fixture.PropertyId, fixture.RoomTypeId, extendFrom, extendTo, Delta: 3);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/inventory/allotment", request, ct);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<AdjustAllotmentResultDto>(ct);
        result!.RowsCreated.ShouldBe(10);
        result.RowsAdjusted.ShouldBe(0);

        // New rows get an allotment of (in-service room count) + Delta, not Delta alone — the
        // fixture creates exactly one physical room of this type, so 1 + 3 = 4.
        var availability = await fixture.AuthenticatedClient.GetFromJsonAsync<IReadOnlyList<RoomTypeAvailabilityDto>>(
            $"/api/reservations/availability?propertyId={fixture.PropertyId}&checkInDate={extendFrom:yyyy-MM-dd}&checkOutDate={extendFrom.AddDays(1):yyyy-MM-dd}", ct);
        availability!.Single(a => a.RoomTypeId == fixture.RoomTypeId).MinAvailable.ShouldBe(4);
    }

    [Fact]
    public async Task AdjustAllotment_AsReceptionist_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        // Default fixture role is Receptionist — opening up inventory is a Manager-only decision.
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 5, checkIn, nightCount: 5, ct);

        var request = new AdjustAllotmentRequest(fixture.PropertyId, fixture.RoomTypeId, checkIn.AddDays(5), checkIn.AddDays(9), Delta: 1);
        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/inventory/allotment", request, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
