using System.Net;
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

namespace StaySphere.IntegrationTests.Scheduling;

/// <summary>
/// Regression coverage for a real bug found only through manual/browser testing: GET
/// /api/scheduling/employees returned 500, not an empty list — EF Core failed to translate an
/// OrderBy applied after a Join into a positional-record projection (the exact same shape
/// GetShiftsForWeekAsync hit and was fixed for), because that query path had no test coverage at
/// all. `dotnet build` cannot catch this class of bug: the LINQ compiles fine and only fails at
/// query-translation time against a real provider.
/// </summary>
[Collection("Integration")]
public class GetEmployeesTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task GetEmployees_ForAPropertyWithStaff_ReturnsThemOrderedWithoutThrowing()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var fixture = await ReservationTestFixture.CreateAsync(
            factory, allotment: 1, DateOnly.FromDateTime(DateTime.UtcNow.Date), nightCount: 1, StaffRole.Manager, ct);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            db.Employees.Add(Employee.Create(fixture.TenantId, fixture.PropertyId, fixture.UserId, "Manager", new Money(28m, "EUR")));
            await db.SaveChangesAsync(ct);
        }

        var response = await fixture.AuthenticatedClient.GetAsync($"/api/scheduling/employees?propertyId={fixture.PropertyId}", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK); // was 500 before the fix
        var employees = await response.Content.ReadFromJsonAsync<List<EmployeeDto>>(ct);
        employees.ShouldNotBeNull();
        employees.Count.ShouldBe(1);
        employees[0].Position.ShouldBe("Manager");
    }
}
