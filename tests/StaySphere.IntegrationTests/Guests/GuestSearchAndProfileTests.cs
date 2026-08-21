using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Guests;

/// <summary>
/// Guest.Phone/Notes existed on the entity but were never written or read anywhere before this —
/// covers search, profile lookup (with reservation history), and the contact-info update.
/// </summary>
[Collection("Integration")]
public class GuestSearchAndProfileTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task Search_ByPartialName_FindsTheGuestAndReflectsUpdatedContactInfo()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(1));
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var uniqueLastName = $"Zephyrine{Guid.NewGuid():N}"[..20];
        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Gale", uniqueLastName, $"gale-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.EnsureSuccessStatusCode();

        var searchResponse = await fixture.AuthenticatedClient.GetAsync(
            $"/api/guests?propertyId={fixture.PropertyId}&search={uniqueLastName}", ct);
        searchResponse.EnsureSuccessStatusCode();
        var results = await searchResponse.Content.ReadFromJsonAsync<PagedResult<GuestSummaryDto>>(ct);
        results!.Items.ShouldHaveSingleItem();
        var guest = results.Items.Single();
        guest.ReservationCount.ShouldBe(1);

        var profileResponse = await fixture.AuthenticatedClient.GetAsync($"/api/guests/{guest.Id}?propertyId={fixture.PropertyId}", ct);
        profileResponse.EnsureSuccessStatusCode();
        var profile = await profileResponse.Content.ReadFromJsonAsync<GuestProfileDto>(ct);
        profile!.Reservations.ShouldHaveSingleItem();
        profile.Phone.ShouldBeNull();

        var updateResponse = await fixture.AuthenticatedClient.PutAsJsonAsync(
            $"/api/guests/{guest.Id}", new UpdateGuestRequest(fixture.PropertyId, "+1-555-0100", "VIP, prefers high floor"), ct);
        updateResponse.EnsureSuccessStatusCode();
        var updated = await updateResponse.Content.ReadFromJsonAsync<GuestProfileDto>(ct);
        updated!.Phone.ShouldBe("+1-555-0100");
        updated.Notes.ShouldBe("VIP, prefers high floor");
    }

    [Fact]
    public async Task Search_WithoutPropertyAccess_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(1));
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var otherFixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var response = await otherFixture.AuthenticatedClient.GetAsync($"/api/guests?propertyId={fixture.PropertyId}", ct);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);
    }
}
