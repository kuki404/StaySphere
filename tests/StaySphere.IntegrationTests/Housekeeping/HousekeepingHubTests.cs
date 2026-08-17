using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Housekeeping;

/// <summary>
/// A real second HubConnection, not a mock — proving the actual wire behavior TaskFlow's README
/// claimed but never had a test for. Also proves the doc-comment principle on HousekeepingHub:
/// joining a group is not itself authorization, a hub method is an endpoint too.
/// </summary>
[Collection("Integration")]
public class HousekeepingHubTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task RoomStatusChange_BroadcastsToEveryConnectionInThePropertyGroup()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, allotment: 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), nightCount: 1, ct);

        await using var connection = new HubConnectionBuilder()
            .WithUrl($"{factory.Server.BaseAddress}hubs/housekeeping", options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(fixture.AccessToken);
            })
            .Build();

        var receivedRoomId = default(Guid?);
        var receivedStatus = default(string?);
        var messageReceived = new TaskCompletionSource();

        connection.On<Guid, string>("RoomStatusChanged", (roomId, status) =>
        {
            receivedRoomId = roomId;
            receivedStatus = status;
            messageReceived.TrySetResult();
        });

        await connection.StartAsync(ct);
        await connection.InvokeAsync("JoinPropertyAsync", fixture.PropertyId, ct);

        var advanceResponse = await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/housekeeping/rooms/{fixture.RoomId}/status",
            new AdvanceHousekeepingStatusRequest("Cleaning"), ct);
        advanceResponse.EnsureSuccessStatusCode();

        var completed = await Task.WhenAny(messageReceived.Task, Task.Delay(TimeSpan.FromSeconds(10), ct));
        completed.ShouldBe(messageReceived.Task, "Timed out waiting for the RoomStatusChanged broadcast.");

        receivedRoomId.ShouldBe(fixture.RoomId);
        receivedStatus.ShouldBe("Cleaning");
    }

    [Fact]
    public async Task JoinPropertyAsync_ForAPropertyTheCallerIsNotAssignedTo_Throws()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;

        // Two independent fixtures — connection uses fixture A's token but tries to join fixture
        // B's property, which fixture A's user has no StaffAssignment for.
        var fixtureA = await ReservationTestFixture.CreateAsync(
            factory, allotment: 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), nightCount: 1, ct);
        var fixtureB = await ReservationTestFixture.CreateAsync(
            factory, allotment: 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), nightCount: 1, ct);

        await using var connection = new HubConnectionBuilder()
            .WithUrl($"{factory.Server.BaseAddress}hubs/housekeeping", options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(fixtureA.AccessToken);
            })
            .Build();

        await connection.StartAsync(ct);

        await Should.ThrowAsync<HubException>(
            () => connection.InvokeAsync("JoinPropertyAsync", fixtureB.PropertyId, ct));
    }
}
