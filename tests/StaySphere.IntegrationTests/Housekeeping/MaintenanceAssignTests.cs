using System.Net;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Housekeeping;

/// <summary>Covers the "assign to me" action the new /maintenance UI relies on.</summary>
[Collection("Integration")]
public class MaintenanceAssignTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task Assign_ThenResolve_TicketNoLongerListedAsOpen()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, firstNight, nightCount: 3, StaffRole.Maintenance, ct);

        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/maintenance/tickets",
            new CreateMaintenanceTicketRequest(fixture.PropertyId, fixture.RoomId, null, "Leaky faucet", "Normal", MakesRoomUnusable: false), ct);
        var ticket = await createResponse.Content.ReadFromJsonAsync<MaintenanceTicketDto>(ct);

        var assignResponse = await fixture.AuthenticatedClient.PostAsync(
            $"/api/maintenance/tickets/{ticket!.Id}/assign/{fixture.UserId}", null, ct);
        assignResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var listAfterAssign = await fixture.AuthenticatedClient.GetFromJsonAsync<IReadOnlyList<MaintenanceTicketDto>>(
            $"/api/maintenance/tickets?propertyId={fixture.PropertyId}", ct);
        listAfterAssign!.Single(t => t.Id == ticket.Id).AssignedToUserId.ShouldBe(fixture.UserId);

        var resolveResponse = await fixture.AuthenticatedClient.PostAsync($"/api/maintenance/tickets/{ticket.Id}/resolve", null, ct);
        resolveResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var listAfterResolve = await fixture.AuthenticatedClient.GetFromJsonAsync<IReadOnlyList<MaintenanceTicketDto>>(
            $"/api/maintenance/tickets?propertyId={fixture.PropertyId}", ct);
        listAfterResolve!.ShouldNotContain(t => t.Id == ticket.Id);
    }
}
