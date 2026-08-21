using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.IntegrationTests.Reservations;

/// <summary>
/// Covers room assignment: RoomAssignment existed as an entity/DbSet with zero call sites anywhere
/// in the codebase before this. A reservation books a room *type*; assigning a specific physical
/// room is a separate step that should be possible once the reservation is Confirmed.
/// </summary>
[Collection("Integration")]
public class AssignRoomTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task AssignRoom_ToAConfirmedReservation_SucceedsAndIsReflectedOnTheReservation()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(1));
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 2, ct);

        // A second room of the same type so there's something to pick from besides the fixture's own.
        Guid secondRoomId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var room = Room.Create(fixture.TenantId, fixture.PropertyId, fixture.RoomTypeId, "102", floor: 1);
            db.Rooms.Add(room);
            await db.SaveChangesAsync(ct);
            secondRoomId = room.Id;
        }

        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "Assign", "Me", $"assignme-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        var confirmResponse = await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);
        confirmResponse.EnsureSuccessStatusCode();

        var assignableResponse = await fixture.AuthenticatedClient.GetAsync($"/api/reservations/{reservation.Id}/assignable-rooms", ct);
        assignableResponse.EnsureSuccessStatusCode();
        var assignable = await assignableResponse.Content.ReadFromJsonAsync<List<AssignableRoomDto>>(ct);
        assignable!.ShouldContain(r => r.Id == secondRoomId);

        var assignResponse = await fixture.AuthenticatedClient.PostAsJsonAsync(
            $"/api/reservations/{reservation.Id}/room-assignment", new AssignRoomRequest(secondRoomId), ct);
        assignResponse.EnsureSuccessStatusCode();
        var assigned = await assignResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);
        assigned!.AssignedRoomId.ShouldBe(secondRoomId);
    }

    [Fact]
    public async Task AssignRoom_AsHousekeeper_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(1));
        // A Receptionist creates and confirms the reservation (Housekeeper can't get past
        // create-reservation's own Receptionist-rank check), then a Housekeeper in the same
        // property attempts the room assignment that should be rejected.
        var receptionist = await ReservationTestFixture.CreateAsync(factory, allotment: 2, checkIn, nightCount: 1, ct);

        var createRequest = new CreateReservationRequest(
            receptionist.PropertyId, receptionist.RoomTypeId, receptionist.RatePlanId, checkIn, checkIn.AddDays(1), RoomCount: 1,
            "No", "Access", $"noaccess-{Guid.NewGuid():N}@test.local");
        var createResponse = await receptionist.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);
        await receptionist.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);

        var email = $"housekeeper-{Guid.NewGuid():N}@test.local";
        var registerResponse = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Other Co", "Other Manager", email, "Passw0rd12345!"), ct);
        var registered = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);

        // The JWT's tenant_id claim is fixed at login time, not looked up live — moving the
        // ApplicationUser into the receptionist's tenant after registration requires a fresh
        // login to pick up a token that actually matches (same pattern as
        // CrossPropertyAuthorizationTests.CreateStaffInSameTenantAsync).
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var appUser = await db.Users.FirstAsync(u => u.Id == registered!.UserId, ct);
            appUser.TenantId = receptionist.TenantId;
            db.StaffAssignments.Add(StaffAssignment.Create(receptionist.TenantId, receptionist.PropertyId, registered!.UserId, StaffRole.Housekeeper));
            await db.SaveChangesAsync(ct);
        }

        var housekeeperClient = factory.CreateClient();
        var loginResponse = await housekeeperClient.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Passw0rd12345!"), ct);
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);
        housekeeperClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var forbiddenResponse = await housekeeperClient.PostAsJsonAsync(
            $"/api/reservations/{reservation.Id}/room-assignment", new AssignRoomRequest(receptionist.RoomId), ct);
        forbiddenResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
