using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Housekeeping;

/// <summary>
/// Regression coverage for a real gap found only by reading every handler and checking for
/// IsAuthorizedForPropertyAsync: seven endpoints had no property-level authorization check at
/// all — CompleteTask, AdvanceRoomStatus, Maintenance Assign/Resolve, Scheduling CancelShift/
/// ClockIn/ClockOut. Tenant isolation still held via the global query filter, but within a tenant
/// any authenticated staff member could act on any property's rooms, tickets, and shifts — and
/// ClockIn in particular took an arbitrary employeeId with nothing stopping one employee from
/// clocking in as another, with labour cost computed straight from those rows.
///
/// The scenario these tests need is "different property, SAME tenant" — a real hotel group with
/// two properties, one rogue staff member. ReservationTestFixture.CreateAsync always registers a
/// brand-new tenant per call, so two independent fixtures are never in the same tenant; using them
/// directly would only prove tenant isolation (already correct — 404, per docs/adr/0002), not the
/// property-scoping bug this file targets. The helpers below build a second property and a second
/// staff member inside one fixture's own tenant instead.
/// </summary>
[Collection("Integration")]
public class CrossPropertyAuthorizationTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task CompleteHousekeepingTask_AtAnotherPropertyInTheSameTenant_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var home = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct);
        var (otherPropertyId, otherRoomId) = await CreateSecondPropertyAsync(home, ct);

        var createResponse = await home.AuthenticatedClient.PostAsJsonAsync("/api/housekeeping/tasks",
            new CreateHousekeepingTaskRequest(otherPropertyId, otherRoomId, checkIn, "Stayover", null), ct);
        createResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden); // home's staff has no assignment at the other property, so even creating fails

        // Prove completion is independently gated too: create the task directly, bypassing the API.
        var taskId = await CreateHousekeepingTaskDirectlyAsync(home, otherPropertyId, otherRoomId, checkIn, ct);
        var completeResponse = await home.AuthenticatedClient.PostAsync($"/api/housekeeping/tasks/{taskId}/complete", null, ct);

        completeResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AdvanceRoomStatus_AtAnotherPropertyInTheSameTenant_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var home = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct);
        var (_, otherRoomId) = await CreateSecondPropertyAsync(home, ct);

        var response = await home.AuthenticatedClient.PostAsJsonAsync(
            $"/api/housekeeping/rooms/{otherRoomId}/status", new AdvanceHousekeepingStatusRequest("Cleaning"), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ResolveMaintenanceTicket_AtAnotherPropertyInTheSameTenant_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var home = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct);
        var (otherPropertyId, otherRoomId) = await CreateSecondPropertyAsync(home, ct);
        var ticketId = await CreateMaintenanceTicketDirectlyAsync(home, otherPropertyId, otherRoomId, ct);

        var assignResponse = await home.AuthenticatedClient.PostAsync(
            $"/api/maintenance/tickets/{ticketId}/assign/{home.UserId}", null, ct);
        var resolveResponse = await home.AuthenticatedClient.PostAsync($"/api/maintenance/tickets/{ticketId}/resolve", null, ct);

        assignResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        resolveResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CancelShift_AtAnotherPropertyInTheSameTenant_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var home = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, StaffRole.Manager, ct);
        var (otherPropertyId, _) = await CreateSecondPropertyAsync(home, ct);
        var shiftId = await CreateShiftDirectlyAsync(home, otherPropertyId, ct);

        var response = await home.AuthenticatedClient.PostAsync($"/api/scheduling/shifts/{shiftId}/cancel", null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ClockIn_ForYourself_Succeeds()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct); // Receptionist rank
        var ownEmployeeId = await CreateEmployeeAsync(fixture, fixture.PropertyId, fixture.UserId, ct);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync(
            "/api/scheduling/time-entries/clock-in", new ClockInRequest(ownEmployeeId, null), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ClockIn_ByAReceptionistOnBehalfOfSomeoneElse_ReturnsForbidden()
    {
        // The bug, proven: before the fix, ClockInRequest carried an arbitrary EmployeeId with no
        // check that the caller was that employee (or privileged enough to act for them) — any
        // authenticated staff member could clock in as anyone.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct); // Receptionist rank
        var someoneElsesEmployeeId = await CreateEmployeeAsync(fixture, fixture.PropertyId, Guid.NewGuid(), ct);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync(
            "/api/scheduling/time-entries/clock-in", new ClockInRequest(someoneElsesEmployeeId, null), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ClockIn_ByAManagerOnBehalfOfSomeoneElse_Succeeds()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, StaffRole.Manager, ct);
        var someoneElsesEmployeeId = await CreateEmployeeAsync(fixture, fixture.PropertyId, Guid.NewGuid(), ct);

        var response = await fixture.AuthenticatedClient.PostAsJsonAsync(
            "/api/scheduling/time-entries/clock-in", new ClockInRequest(someoneElsesEmployeeId, null), ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ClockOut_BySomeoneElseInTheSameTenant_ReturnsForbidden_ButTheOwnerCanClockOut()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var owner = await ReservationTestFixture.CreateAsync(factory, 1, checkIn, 1, ct);
        var ownEmployeeId = await CreateEmployeeAsync(owner, owner.PropertyId, owner.UserId, ct);

        var clockInResponse = await owner.AuthenticatedClient.PostAsJsonAsync(
            "/api/scheduling/time-entries/clock-in", new ClockInRequest(ownEmployeeId, null), ct);
        var entry = await clockInResponse.Content.ReadFromJsonAsync<TimeEntryDto>(ct);

        // A different Receptionist in the SAME tenant, at the SAME property, tries to clock the owner out.
        var bystanderClient = await CreateStaffInSameTenantAsync(owner, owner.PropertyId, StaffRole.Receptionist, ct);

        var bystanderAttempt = await bystanderClient.PostAsync($"/api/scheduling/time-entries/{entry!.Id}/clock-out", null, ct);
        bystanderAttempt.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var ownerClockOut = await owner.AuthenticatedClient.PostAsync($"/api/scheduling/time-entries/{entry.Id}/clock-out", null, ct);
        ownerClockOut.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- Helpers ----

    /// <summary>Adds a second Property (with one Room) to an existing fixture's own tenant — the home staff member has no StaffAssignment there, which is exactly the scenario these tests need.</summary>
    private async Task<(Guid PropertyId, Guid RoomId)> CreateSecondPropertyAsync(ReservationTestFixture.Context home, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var property = Property.Create(home.TenantId, "Second Property", "UTC", "EUR", DateOnly.FromDateTime(DateTime.UtcNow.Date));
        db.Properties.Add(property);
        var roomType = RoomType.Create(home.TenantId, property.Id, "Other Room", "Test room", 2, new Money(100m, "EUR"));
        db.RoomTypes.Add(roomType);
        var room = Room.Create(home.TenantId, property.Id, roomType.Id, "201", floor: 2);
        db.Rooms.Add(room);

        await db.SaveChangesAsync(ct);
        return (property.Id, room.Id);
    }

    private async Task<Guid> CreateHousekeepingTaskDirectlyAsync(
        ReservationTestFixture.Context home, Guid propertyId, Guid roomId, DateOnly date, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var task = HousekeepingTask.Create(home.TenantId, propertyId, roomId, date, HousekeepingTaskType.Stayover, null);
        db.HousekeepingTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task.Id;
    }

    private async Task<Guid> CreateMaintenanceTicketDirectlyAsync(
        ReservationTestFixture.Context home, Guid propertyId, Guid roomId, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var ticket = MaintenanceTicket.Create(
            home.TenantId, propertyId, string.Empty, "Broken lamp", MaintenanceTicketPriority.Normal, roomId, false);
        db.MaintenanceTickets.Add(ticket);
        await db.SaveChangesAsync(ct);
        return ticket.Id;
    }

    private async Task<Guid> CreateShiftDirectlyAsync(ReservationTestFixture.Context home, Guid propertyId, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var employee = Employee.Create(home.TenantId, propertyId, Guid.NewGuid(), "Receptionist", new Money(20m, "EUR"));
        db.Employees.Add(employee);
        var start = DateTime.UtcNow.Date.AddDays(1).AddHours(9);
        var shift = Shift.Create(home.TenantId, propertyId, employee.Id, start, start.AddHours(8), "Receptionist");
        db.Shifts.Add(shift);
        await db.SaveChangesAsync(ct);
        return shift.Id;
    }

    private async Task<Guid> CreateEmployeeAsync(ReservationTestFixture.Context fixture, Guid propertyId, Guid userId, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var employee = Employee.Create(fixture.TenantId, propertyId, userId, "Receptionist", new Money(20m, "EUR"));
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return employee.Id;
    }

    /// <summary>
    /// Registers a brand-new user (which mints its own tenant), then reassigns them into the
    /// target tenant and re-logs-in so the JWT's tenant_id claim reflects the reassignment — the
    /// claim is baked in at login time, not looked up live, so a DB-only reassignment isn't enough.
    /// Mirrors the technique TaskFlow's own test suite uses for the same "second staff member,
    /// same tenant" scenario.
    /// </summary>
    private async Task<HttpClient> CreateStaffInSameTenantAsync(
        ReservationTestFixture.Context home, Guid propertyId, StaffRole role, CancellationToken ct)
    {
        var client = factory.CreateClient();
        var email = $"staff-{Guid.NewGuid():N}@test.local";
        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Throwaway Tenant", "Bystander", email, "Passw0rd12345!"), ct);
        var registered = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == registered!.UserId, ct);
            user.TenantId = home.TenantId;
            db.StaffAssignments.Add(StaffAssignment.Create(home.TenantId, propertyId, registered!.UserId, role));
            await db.SaveChangesAsync(ct);
        }

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Passw0rd12345!"), ct);
        var loggedIn = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loggedIn!.AccessToken);
        return client;
    }
}
