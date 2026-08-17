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

[Collection("Integration")]
public class SchedulingTests(StaySphereWebApplicationFactory factory)
{
    private static readonly DateTime MondayNineAm = NextMonday();

    private static DateTime NextMonday()
    {
        var today = DateTime.UtcNow.Date;
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        daysUntilMonday = daysUntilMonday == 0 ? 7 : daysUntilMonday; // always a future Monday, never "today"
        return today.AddDays(daysUntilMonday).AddHours(9);
    }

    private async Task<Guid> CreateEmployeeAsync(StaySphereWebApplicationFactory f, ReservationTestFixture.Context fixture, CancellationToken ct)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var employee = Employee.Create(fixture.TenantId, fixture.PropertyId, fixture.UserId, "Receptionist", new Money(20m, "EUR"));
        db.Employees.Add(employee);
        await db.SaveChangesAsync(ct);
        return employee.Id;
    }

    [Fact]
    public async Task CreateShift_OverlappingAnExistingShift_ReturnsConflict()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, 1, DateOnly.FromDateTime(MondayNineAm), 1, StaffRole.Manager, ct);
        var employeeId = await CreateEmployeeAsync(factory, fixture, ct);

        var first = new CreateShiftRequest(fixture.PropertyId, employeeId, MondayNineAm, MondayNineAm.AddHours(8), "Receptionist");
        var firstResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", first, ct);
        firstResponse.StatusCode.ShouldBe(HttpStatusCode.Created);

        var overlapping = new CreateShiftRequest(
            fixture.PropertyId, employeeId, MondayNineAm.AddHours(4), MondayNineAm.AddHours(12), "Receptionist");
        var overlappingResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", overlapping, ct);

        overlappingResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateShift_WithLessThanMinimumRest_ReturnsConflict()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, 1, DateOnly.FromDateTime(MondayNineAm), 1, StaffRole.Manager, ct);
        var employeeId = await CreateEmployeeAsync(factory, fixture, ct);

        var first = new CreateShiftRequest(fixture.PropertyId, employeeId, MondayNineAm, MondayNineAm.AddHours(8), "Receptionist");
        await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", first, ct);

        // Starts only 4 hours after the first shift ends — well under the 8-hour minimum rest.
        var tooSoon = new CreateShiftRequest(
            fixture.PropertyId, employeeId, MondayNineAm.AddHours(12), MondayNineAm.AddHours(16), "Receptionist");
        var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", tooSoon, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateShift_PushingEmployeeOverWeeklyCap_ReturnsConflict()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, 1, DateOnly.FromDateTime(MondayNineAm), 1, StaffRole.Manager, ct);
        var employeeId = await CreateEmployeeAsync(factory, fixture, ct);

        // Six 8-hour shifts on six consecutive days = 48 hours, exactly at the cap, each with
        // enough rest between them.
        for (var day = 0; day < 6; day++)
        {
            var start = MondayNineAm.AddDays(day);
            var request = new CreateShiftRequest(fixture.PropertyId, employeeId, start, start.AddHours(8), "Receptionist");
            var response = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", request, ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, $"day {day} shift should have been accepted");
        }

        // A 7th shift, same week, would push the employee over the 48-hour cap.
        var seventhStart = MondayNineAm.AddDays(6);
        var seventh = new CreateShiftRequest(fixture.PropertyId, employeeId, seventhStart, seventhStart.AddHours(4), "Receptionist");
        var seventhResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", seventh, ct);

        seventhResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task GetShiftsForWeek_ReturnsOnlyShiftsInThatWeek()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, 1, DateOnly.FromDateTime(MondayNineAm), 1, StaffRole.Manager, ct);
        var employeeId = await CreateEmployeeAsync(factory, fixture, ct);

        var thisWeek = new CreateShiftRequest(fixture.PropertyId, employeeId, MondayNineAm, MondayNineAm.AddHours(8), "Receptionist");
        await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", thisWeek, ct);

        var nextWeekStart = MondayNineAm.AddDays(9); // clear of both overlap and rest windows
        var nextWeek = new CreateShiftRequest(fixture.PropertyId, employeeId, nextWeekStart, nextWeekStart.AddHours(8), "Receptionist");
        await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", nextWeek, ct);

        var weekStart = DateOnly.FromDateTime(MondayNineAm);
        var response = await fixture.AuthenticatedClient.GetFromJsonAsync<List<ShiftDto>>(
            $"/api/scheduling/shifts?propertyId={fixture.PropertyId}&weekStart={weekStart:yyyy-MM-dd}", ct);

        response!.Count.ShouldBe(1);
        response[0].StartUtc.ShouldBe(MondayNineAm, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task GetLabourCost_ComputesHoursTimesRate()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, 1, DateOnly.FromDateTime(MondayNineAm), 1, StaffRole.Manager, ct);
        var employeeId = await CreateEmployeeAsync(factory, fixture, ct); // 20 EUR/hour, set in CreateEmployeeAsync

        var shift = new CreateShiftRequest(fixture.PropertyId, employeeId, MondayNineAm, MondayNineAm.AddHours(8), "Receptionist");
        await fixture.AuthenticatedClient.PostAsJsonAsync("/api/scheduling/shifts", shift, ct);

        var weekStart = DateOnly.FromDateTime(MondayNineAm);
        var response = await fixture.AuthenticatedClient.GetFromJsonAsync<List<LabourCostDto>>(
            $"/api/scheduling/labour-cost?propertyId={fixture.PropertyId}&weekStart={weekStart:yyyy-MM-dd}", ct);

        response!.Count.ShouldBe(1);
        response[0].TotalHours.ShouldBe(8);
        response[0].TotalCost.ShouldBe(160m); // 8 hours * 20 EUR/hour
    }
}
