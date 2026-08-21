using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;

namespace StaySphere.IntegrationTests.Reservations;

/// <summary>
/// Regression coverage for the headline reported bug: a booking made through the app was
/// unfindable and effectively "disappeared". Reproduced live — a reservation created for today
/// starts Pending, and the front-desk dashboard's arrivals tile only shows Confirmed reservations
/// for today, so a brand-new booking showed zero arrivals and there was no other list page in the
/// entire app to find it on. This endpoint is the fix.
/// </summary>
[Collection("Integration")]
public class ListReservationsTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task List_FindsAPendingReservation_ThatTheDashboardArrivalsTileCannotShow()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Never", "Found", $"neverfound-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        var created = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);
        created!.Status.ShouldBe(nameof(ReservationStatus.Pending));

        // Proof this is the exact bug: the front-desk dashboard shows nothing for it.
        var frontDesk = await fixture.AuthenticatedClient.GetFromJsonAsync<FrontDeskSummaryDto>(
            $"/api/reservations/front-desk?propertyId={fixture.PropertyId}&businessDate={checkIn:yyyy-MM-dd}", ct);
        frontDesk!.Arrivals.ShouldNotContain(r => r.Id == created.Id);

        // But the list finds it.
        var list = await fixture.AuthenticatedClient.GetFromJsonAsync<PagedResult<ReservationSummaryDto>>(
            $"/api/reservations?propertyId={fixture.PropertyId}", ct);
        list!.Items.ShouldContain(r => r.Id == created.Id && r.Status == "Pending");
    }

    [Fact]
    public async Task List_FilterByStatus_ReturnsOnlyMatchingReservations()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, checkIn, nightCount: 1, ct);

        var pendingRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Still", "Pending", $"pending-{Guid.NewGuid():N}@test.local");
        var pendingResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", pendingRequest, ct);
        var pending = await pendingResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        var confirmedRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Got", "Confirmed", $"confirmed-{Guid.NewGuid():N}@test.local");
        var confirmedResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", confirmedRequest, ct);
        var confirmed = await confirmedResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);
        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{confirmed!.Id}/confirm", null, ct);

        var list = await fixture.AuthenticatedClient.GetFromJsonAsync<PagedResult<ReservationSummaryDto>>(
            $"/api/reservations?propertyId={fixture.PropertyId}&status=Confirmed", ct);

        list!.Items.ShouldContain(r => r.Id == confirmed.Id);
        list.Items.ShouldNotContain(r => r.Id == pending!.Id);
    }

    [Fact]
    public async Task List_SearchByConfirmationCode_FindsTheReservation()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Search", "Target", $"searchtarget-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        var created = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        var list = await fixture.AuthenticatedClient.GetFromJsonAsync<PagedResult<ReservationSummaryDto>>(
            $"/api/reservations?propertyId={fixture.PropertyId}&search={created!.ConfirmationCode}", ct);

        list!.Items.Count.ShouldBe(1);
        list.Items[0].Id.ShouldBe(created.Id);
    }

    [Fact]
    public async Task List_ForUnauthorizedStaffRole_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixtureA = await ReservationTestFixture.CreateAsync(factory, allotment: 1, checkIn, nightCount: 1, ct);
        var fixtureB = await ReservationTestFixture.CreateAsync(factory, allotment: 1, checkIn, nightCount: 1, ct);

        // Fixture A's staff has no StaffAssignment at fixture B's property.
        var response = await fixtureA.AuthenticatedClient.GetAsync($"/api/reservations?propertyId={fixtureB.PropertyId}", ct);

        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.Forbidden);
    }
}
