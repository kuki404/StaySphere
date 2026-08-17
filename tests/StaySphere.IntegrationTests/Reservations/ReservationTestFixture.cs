using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.IntegrationTests.Reservations;

/// <summary>
/// Builds a fully-scoped test fixture: a tenant/user via the real /api/auth/register endpoint
/// (so the JWT's claims are exactly what production issues), then a Property/RoomType/RatePlan
/// and inventory row written directly through a DbContext scope — there is no "create property"
/// API endpoint yet (out of scope for this phase), so fixture data goes in the same way a seed
/// migration would.
/// </summary>
public static class ReservationTestFixture
{
    public sealed record Context(
        Guid TenantId, Guid PropertyId, Guid RoomTypeId, Guid RatePlanId, Guid RoomId, Guid UserId,
        string AccessToken, HttpClient AuthenticatedClient);

    public static Task<Context> CreateAsync(
        StaySphereWebApplicationFactory factory, int allotment, DateOnly firstNight, int nightCount, CancellationToken ct) =>
        CreateAsync(factory, allotment, firstNight, nightCount, StaffRole.Receptionist, ct);

    public static async Task<Context> CreateAsync(
        StaySphereWebApplicationFactory factory, int allotment, DateOnly firstNight, int nightCount, StaffRole role, CancellationToken ct)
    {
        var client = factory.CreateClient();

        var email = $"fixture-{Guid.NewGuid():N}@test.local";
        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Fixture Hotels", "Fixture Manager", email, "Passw0rd12345!"), ct);
        registerResponse.EnsureSuccessStatusCode();
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(ct);

        Guid propertyId, roomTypeId, ratePlanId, roomId;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

            var property = Property.Create(auth!.TenantId, "Fixture Property", "UTC", "EUR", firstNight);
            db.Properties.Add(property);

            var roomType = RoomType.Create(
                auth.TenantId, property.Id, "Fixture Room", "Test room", 2, new Money(100m, "EUR"));
            db.RoomTypes.Add(roomType);

            var ratePlan = RatePlan.Create(
                auth.TenantId, property.Id, roomType.Id, "Fixture Flexible", true, 24, 1.0m);
            db.RatePlans.Add(ratePlan);

            for (var i = 0; i < nightCount; i++)
            {
                db.RoomTypeInventories.Add(RoomTypeInventory.Create(
                    auth.TenantId, property.Id, roomType.Id, firstNight.AddDays(i), allotment));
            }

            var room = Room.Create(auth.TenantId, property.Id, roomType.Id, "101", floor: 1);
            db.Rooms.Add(room);

            // Default role is Receptionist, which outranks both Housekeeper and Maintenance in
            // StaffRole's ordering — enough for every ">=" check the reservations/housekeeping/
            // maintenance endpoints use. Scheduling endpoints require Manager/Accountant, so those
            // tests pass a higher role explicitly.
            db.StaffAssignments.Add(StaffAssignment.Create(auth.TenantId, property.Id, auth.UserId, role));

            await db.SaveChangesAsync(ct);

            propertyId = property.Id;
            roomTypeId = roomType.Id;
            ratePlanId = ratePlan.Id;
            roomId = room.Id;
        }

        // Re-login: the token minted at registration doesn't know about the StaffAssignment
        // created afterward — StaffRole is looked up per-request against the real row, not baked
        // into the JWT, so no new token is actually needed for that. Kept as a plain new client
        // with the original token attached, matching how the real Blazor client attaches it.
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        return new Context(auth.TenantId, propertyId, roomTypeId, ratePlanId, roomId, auth.UserId, auth.AccessToken, client);
    }
}
