using System.Net;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;

namespace StaySphere.IntegrationTests.Reservations;

/// <summary>
/// Regression coverage for a real bug found only through manual/browser testing, not by any test
/// that existed before this file: GET /api/reservations/availability always returned an empty
/// list. ReservationService.GetAvailabilityAsync wraps its EF queries in AvailabilityCache's
/// HybridCache.GetOrCreateAsync — and HybridCache's stampede-protection factory runs detached
/// from the calling request's ExecutionContext (by design, since the same in-flight Task can be
/// shared across multiple unrelated concurrent callers for the same key). That severs
/// IHttpContextAccessor's AsyncLocal flow, so the scoped ICurrentTenantProvider the DbContext's
/// global query filters read from saw a null tenant inside the factory, and every tenant-filtered
/// query silently compiled to `WHERE 0 = 1`. Every other endpoint's tests passed throughout,
/// because none of them route through a HybridCache-wrapped factory — this is the only one that
/// does, and it is exactly why the gap went unnoticed until real requests were driven through it.
/// </summary>
[Collection("Integration")]
public class GetAvailabilityTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task GetAvailability_ForAPropertyWithInventory_ReturnsTheRoomType()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 5, firstNight, nightCount: 3, ct);

        var response = await fixture.AuthenticatedClient.GetAsync(
            $"/api/reservations/availability?propertyId={fixture.PropertyId}&checkInDate={firstNight:yyyy-MM-dd}&checkOutDate={firstNight.AddDays(1):yyyy-MM-dd}",
            ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var results = await response.Content.ReadFromJsonAsync<List<RoomTypeAvailabilityDto>>(ct);

        results.ShouldNotBeNull();
        results.ShouldNotBeEmpty(); // this is the assertion that failed before the fix
        results[0].RoomTypeId.ShouldBe(fixture.RoomTypeId);
        results[0].RatePlanId.ShouldBe(fixture.RatePlanId);
        results[0].MinAvailable.ShouldBe(5);
    }

    [Fact]
    public async Task GetAvailability_TwiceInARow_SecondCallIsServedFromCacheWithTheSameCorrectResult()
    {
        // The bug above hid behind the cache in a subtler way too: even after a fix that only
        // reads the tenant correctly on a cache MISS, a stale cached empty result from an earlier
        // broken call would still poison every later call for the same key. Asserting the second
        // (cache-hit) call independently guards against that regression shape specifically.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, firstNight, nightCount: 2, ct);
        var url = $"/api/reservations/availability?propertyId={fixture.PropertyId}&checkInDate={firstNight:yyyy-MM-dd}&checkOutDate={firstNight.AddDays(1):yyyy-MM-dd}";

        var first = await (await fixture.AuthenticatedClient.GetAsync(url, ct)).Content.ReadFromJsonAsync<List<RoomTypeAvailabilityDto>>(ct);
        var second = await (await fixture.AuthenticatedClient.GetAsync(url, ct)).Content.ReadFromJsonAsync<List<RoomTypeAvailabilityDto>>(ct);

        first.ShouldNotBeEmpty();
        second.ShouldNotBeEmpty();
        second![0].MinAvailable.ShouldBe(first![0].MinAvailable);
    }
}
