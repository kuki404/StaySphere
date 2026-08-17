using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.IntegrationTests.Reservations;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.IntegrationTests.Housekeeping;

/// <summary>
/// The cross-module coupling the plan calls out: resolving a maintenance ticket as "room
/// unusable" must touch three aggregates in one transaction — the ticket, the room, and the
/// availability ledger — and reverse cleanly when the ticket is resolved.
/// </summary>
[Collection("Integration")]
public class MaintenanceInventoryLinkTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task CreatingRoomUnusableTicket_DecrementsAllotment_AndFlipsRoomOutOfOrder()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, firstNight, nightCount: 5, ct);

        var ticketRequest = new CreateMaintenanceTicketRequest(
            fixture.PropertyId, fixture.RoomId, null, "AC unit leaking onto the floor", "High", MakesRoomUnusable: true);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/maintenance/tickets", ticketRequest, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var room = await db.Rooms.IgnoreQueryFilters().SingleAsync(r => r.Id == fixture.RoomId, ct);
        room.IsOutOfOrder.ShouldBeTrue();

        var inventoryRows = await db.RoomTypeInventories.IgnoreQueryFilters()
            .Where(i => i.PropertyId == fixture.PropertyId && i.RoomTypeId == fixture.RoomTypeId)
            .OrderBy(i => i.Date)
            .ToListAsync(ct);

        // Started at allotment 3 everywhere; every future-dated row drops by exactly 1.
        inventoryRows.ShouldAllBe(row => row.Allotment == 2);
    }

    [Fact]
    public async Task ResolvingRoomUnusableTicket_RestoresAllotment_AndClearsOutOfOrder()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, firstNight, nightCount: 5, ct);

        var ticketRequest = new CreateMaintenanceTicketRequest(
            fixture.PropertyId, fixture.RoomId, null, "Broken window latch", "Normal", MakesRoomUnusable: true);
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/maintenance/tickets", ticketRequest, ct);
        var ticket = await createResponse.Content.ReadFromJsonAsync<MaintenanceTicketDto>(ct);

        var resolveResponse = await fixture.AuthenticatedClient.PostAsync($"/api/maintenance/tickets/{ticket!.Id}/resolve", null, ct);
        resolveResponse.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var room = await db.Rooms.IgnoreQueryFilters().SingleAsync(r => r.Id == fixture.RoomId, ct);
        room.IsOutOfOrder.ShouldBeFalse();

        var inventoryRows = await db.RoomTypeInventories.IgnoreQueryFilters()
            .Where(i => i.PropertyId == fixture.PropertyId && i.RoomTypeId == fixture.RoomTypeId)
            .ToListAsync(ct);

        // Back to the original allotment — the decrement and the restore are symmetric.
        inventoryRows.ShouldAllBe(row => row.Allotment == 3);
    }

    [Fact]
    public async Task CreatingTicket_WithoutMakesRoomUnusable_DoesNotTouchInventoryOrRoom()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var firstNight = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, firstNight, nightCount: 2, ct);

        var ticketRequest = new CreateMaintenanceTicketRequest(
            fixture.PropertyId, fixture.RoomId, null, "Squeaky door hinge", "Low", MakesRoomUnusable: false);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/maintenance/tickets", ticketRequest, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var room = await db.Rooms.IgnoreQueryFilters().SingleAsync(r => r.Id == fixture.RoomId, ct);
        room.IsOutOfOrder.ShouldBeFalse();

        var inventoryRows = await db.RoomTypeInventories.IgnoreQueryFilters()
            .Where(i => i.PropertyId == fixture.PropertyId && i.RoomTypeId == fixture.RoomTypeId)
            .ToListAsync(ct);
        inventoryRows.ShouldAllBe(row => row.Allotment == 3);
    }
}
