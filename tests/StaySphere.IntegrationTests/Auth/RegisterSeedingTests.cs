using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;

namespace StaySphere.IntegrationTests.Auth;

/// <summary>
/// Before this fix, /api/auth/register created a Tenant + user and nothing else — the new
/// account had no StaffAssignment anywhere, so GET /api/properties/mine returned [] and every
/// page in the app was unreachable. Register now also seeds a starter Property with the
/// registering user as its Manager, so the account is immediately usable.
/// </summary>
[Collection("Integration")]
public class RegisterSeedingTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task Register_SeedsAStarterProperty_VisibleImmediatelyViaPropertiesMine()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Newcomer Hotels", "New Manager", $"newcomer-{Guid.NewGuid():N}@test.local", "Passw0rd12345!"), ct);
        registerResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var properties = await client.GetFromJsonAsync<IReadOnlyList<PropertyDto>>("/api/properties/mine", ct);

        properties.ShouldNotBeNull();
        properties.ShouldHaveSingleItem();
        properties![0].Name.ShouldContain("Newcomer Hotels");
    }

    [Fact]
    public async Task Register_SeededManager_CanImmediatelyManageScheduling()
    {
        // Proves the StaffAssignment(Manager) + Employee seeding is real, not just a Property row
        // — Manager is the minimum role GetEmployees requires, and the seeded Employee row is what
        // makes the registering user pickable for shifts and clock-in/out.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Solo Hotels", "Solo Manager", $"solo-{Guid.NewGuid():N}@test.local", "Passw0rd12345!"), ct);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var properties = await client.GetFromJsonAsync<IReadOnlyList<PropertyDto>>("/api/properties/mine", ct);
        var propertyId = properties!.Single().Id;

        var employeesResponse = await client.GetAsync($"/api/scheduling/employees?propertyId={propertyId}", ct);
        employeesResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var employees = await employeesResponse.Content.ReadFromJsonAsync<IReadOnlyList<EmployeeDto>>(ct);

        employees.ShouldNotBeNull();
        employees.ShouldHaveSingleItem();
        employees![0].Position.ShouldBe("Manager");
    }
}
