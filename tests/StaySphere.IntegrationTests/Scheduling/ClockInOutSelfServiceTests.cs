using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Scheduling;

/// <summary>
/// GET /api/scheduling/employees is Manager-gated, which meant a non-Manager staff member had no
/// way to discover their own EmployeeId to clock in — the new /employees/me and /time-entries/open
/// self-lookup endpoints back the Scheduling page's clock-in/out button.
/// </summary>
[Collection("Integration")]
public class ClockInOutSelfServiceTests(StaySphereWebApplicationFactory factory)
{
    private async Task<Guid> CreateEmployeeAsync(ReservationTestFixture.Context fixture, CancellationToken ct)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var employee = Employee.Create(fixture.TenantId, fixture.PropertyId, fixture.UserId, "Housekeeper", new Money(16m, "EUR"));
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return employee.Id;
    }

    [Fact]
    public async Task GetMyEmployee_ForNonManagerStaff_ReturnsOwnRecord_WhereFullListWouldBeForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        // Housekeeper is below the Manager minimum GetEmployees requires.
        var fixture = await ReservationTestFixture.CreateAsync(factory, 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), 1, StaffRole.Housekeeper, ct);
        var employeeId = await CreateEmployeeAsync(fixture, ct);

        var forbiddenResponse = await fixture.AuthenticatedClient.GetAsync($"/api/scheduling/employees?propertyId={fixture.PropertyId}", ct);
        forbiddenResponse.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var meResponse = await fixture.AuthenticatedClient.GetAsync($"/api/scheduling/employees/me?propertyId={fixture.PropertyId}", ct);
        meResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var me = await meResponse.Content.ReadFromJsonAsync<EmployeeDto>(ct);
        me!.Id.ShouldBe(employeeId);
    }

    [Fact]
    public async Task ClockIn_ThenOpenTimeEntry_ThenClockOut_RoundTrips()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(factory, 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), 1, StaffRole.Housekeeper, ct);
        var employeeId = await CreateEmployeeAsync(fixture, ct);

        var openBeforeClockIn = await fixture.AuthenticatedClient.GetAsync($"/api/scheduling/time-entries/open?employeeId={employeeId}", ct);
        openBeforeClockIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var bodyBeforeClockIn = await openBeforeClockIn.Content.ReadAsStringAsync(ct);
        (string.IsNullOrEmpty(bodyBeforeClockIn) || bodyBeforeClockIn == "null").ShouldBeTrue();

        var clockInResponse = await fixture.AuthenticatedClient.PostAsJsonAsync(
            "/api/scheduling/time-entries/clock-in", new ClockInRequest(employeeId, null), ct);
        clockInResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var entry = await clockInResponse.Content.ReadFromJsonAsync<TimeEntryDto>(ct);

        var openAfterClockIn = await fixture.AuthenticatedClient.GetFromJsonAsync<TimeEntryDto?>(
            $"/api/scheduling/time-entries/open?employeeId={employeeId}", ct);
        openAfterClockIn!.Id.ShouldBe(entry!.Id);

        var clockOutResponse = await fixture.AuthenticatedClient.PostAsync($"/api/scheduling/time-entries/{entry.Id}/clock-out", null, ct);
        clockOutResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var openAfterClockOutResponse = await fixture.AuthenticatedClient.GetAsync(
            $"/api/scheduling/time-entries/open?employeeId={employeeId}", ct);
        var bodyAfterClockOut = await openAfterClockOutResponse.Content.ReadAsStringAsync(ct);
        (string.IsNullOrEmpty(bodyAfterClockOut) || bodyAfterClockOut == "null").ShouldBeTrue();
    }
}
