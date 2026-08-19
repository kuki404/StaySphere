using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StaySphere.Domain.Common;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.Identity;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Seed;

/// <summary>
/// Runs migrations and, if the database is empty, seeds two demo tenants (Aurora Hotels, Meridian
/// Stays) so the app is usable with zero typing on first run — one property each, staff covering
/// every StaffRole, rooms, rate plans, and enough inventory to try a booking immediately. Two
/// tenants (not one) so the "another tenant's data is simply invisible" story from docs/adr/0002
/// is demonstrable without writing a second account.
/// </summary>
public static class DbInitializer
{
    public static async Task RunAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        await db.Database.MigrateAsync();

        if (await db.Tenants.IgnoreQueryFilters().AnyAsync())
        {
            return;
        }

        await SeedTenantAsync(db, userManager, "Aurora Hotels", "aurora", demoRoomCount: 6);
        await SeedTenantAsync(db, userManager, "Meridian Stays", "meridian", demoRoomCount: 4);
    }

    private static async Task SeedTenantAsync(
        StaySphereDbContext db, UserManager<ApplicationUser> userManager, string tenantName, string slug, int demoRoomCount)
    {
        var tenant = Tenant.Create(tenantName);
        db.Tenants.Add(tenant);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var property = Property.Create(tenant.Id, $"{tenantName} — Downtown", "UTC", "EUR", today);
        db.Properties.Add(property);

        var roomType = RoomType.Create(
            tenant.Id, property.Id, "Standard Double", "Queen bed, city view", maxOccupancy: 2,
            baseRate: new Money(120m, "EUR"), amenities: "Wi-Fi, TV, minibar");
        db.RoomTypes.Add(roomType);

        var ratePlan = RatePlan.Create(
            tenant.Id, property.Id, roomType.Id, "Flexible", isRefundable: true,
            cancellationWindowHours: 24, priceModifier: 1.0m);
        db.RatePlans.Add(ratePlan);

        var rooms = new List<Room>();
        for (var i = 1; i <= demoRoomCount; i++)
        {
            var room = Room.Create(tenant.Id, property.Id, roomType.Id, number: (100 + i).ToString(), floor: 1);
            rooms.Add(room);
        }
        db.Rooms.AddRange(rooms);

        // 60 days of ledger rows so the availability calendar has something to show immediately.
        var inventory = new List<RoomTypeInventory>();
        for (var offset = 0; offset < 60; offset++)
        {
            inventory.Add(RoomTypeInventory.Create(tenant.Id, property.Id, roomType.Id, today.AddDays(offset), demoRoomCount));
        }
        db.RoomTypeInventories.AddRange(inventory);

        // One demo user per role, all sharing the password "Demo12345678!" per the login page's
        // seeded-demo-buttons pattern (BookIt/ShopSphere/TaskFlow all do this).
        var roles = new[]
        {
            (StaffRole.Manager, "manager"), (StaffRole.Receptionist, "receptionist"),
            (StaffRole.Housekeeper, "housekeeper"), (StaffRole.Maintenance, "maintenance"),
            (StaffRole.Accountant, "accountant")
        };

        foreach (var (role, localPart) in roles)
        {
            var user = new ApplicationUser
            {
                // IdentityUser<Guid> does NOT auto-generate Id in its constructor (unlike the
                // string-keyed IdentityUser, which defaults to a new GUID string) — leaving this
                // unset means every seeded user gets the same Guid.Empty, which collides on the
                // first insert into a table with a unique index on UserId.
                Id = Guid.NewGuid(),
                UserName = $"{localPart}@{slug}.local",
                Email = $"{localPart}@{slug}.local",
                EmailConfirmed = true,
                TenantId = tenant.Id,
                DisplayName = $"{tenantName} {role}"
            };

            // Must satisfy AddIdentityCore's RequiredLength = 12 (see Api/Extensions) — a shorter
            // demo password fails Identity's validation and CreateAsync silently returns without
            // inserting a row, which produced a real bug here: every "seeded" login then 401'd
            // because the user row never existed.
            var createResult = await userManager.CreateAsync(user, "Demo12345678!");
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to seed demo user {user.Email}: " +
                    string.Join("; ", createResult.Errors.Select(e => e.Description)));
            }

            db.StaffAssignments.Add(StaffAssignment.Create(tenant.Id, property.Id, user.Id, role));

            // An Employee row too, not just a StaffAssignment — Scheduling needs it to offer the
            // user as a pickable employee for shifts, and it carries the hourly rate labour-cost
            // reporting needs. Rate varies a little by role so the labour-cost report isn't flat.
            var hourlyRate = role switch
            {
                StaffRole.Manager => 28m,
                StaffRole.Accountant => 24m,
                StaffRole.Maintenance => 20m,
                StaffRole.Receptionist => 18m,
                _ => 16m
            };
            db.Employees.Add(Employee.Create(tenant.Id, property.Id, user.Id, role.ToString(), new Money(hourlyRate, "EUR")));
        }

        await db.SaveChangesAsync();
    }
}
