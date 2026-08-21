using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.Infrastructure.BackgroundJobs;
using StaySphere.Infrastructure.Persistence;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.NightAudit;

[Collection("Integration")]
public class NightAuditTests(StaySphereWebApplicationFactory factory)
{
    private static async Task<Guid> CreateCheckedInReservationAsync(
        ReservationTestFixture.Context fixture, DateOnly checkIn, DateOnly checkOut, CancellationToken ct)
    {
        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkOut, RoomCount: 1,
            "Guest", "Stayer", $"guest-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.EnsureSuccessStatusCode();
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);
        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation.Id}/check-in", null, ct);

        return reservation.Id;
    }

    private static async Task<Guid> CreateConfirmedNoShowCandidateAsync(
        ReservationTestFixture.Context fixture, DateOnly checkIn, DateOnly checkOut, CancellationToken ct)
    {
        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, checkIn, checkOut, RoomCount: 1,
            "Never", "Showed", $"noshow-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.EnsureSuccessStatusCode();
        var reservation = await createResponse.Content.ReadFromJsonAsync<ReservationDto>(ct);

        await fixture.AuthenticatedClient.PostAsync($"/api/reservations/{reservation!.Id}/confirm", null, ct);
        return reservation.Id;
    }

    [Fact]
    public async Task RunNightAudit_PostsRoomChargeToOpenFolio_AndAdvancesBusinessDate()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 3, StaffRole.Manager, ct);

        var reservationId = await CreateCheckedInReservationAsync(fixture, checkIn, checkIn.AddDays(2), ct);

        var auditResponse = await fixture.AuthenticatedClient.PostAsync($"/api/properties/{fixture.PropertyId}/night-audit", null, ct);
        auditResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await auditResponse.Content.ReadFromJsonAsync<NightAuditResultDto>(ct);

        result!.AlreadyRun.ShouldBeFalse();
        result.RoomChargesPosted.ShouldBe(1); // one checked-in reservation with a night on tonight's business date
        result.BusinessDate.ShouldBe(checkIn);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var property = await db.Properties.IgnoreQueryFilters().FirstAsync(p => p.Id == fixture.PropertyId, ct);
        property.CurrentBusinessDate.ShouldBe(checkIn.AddDays(1)); // rolled forward by exactly one day

        var folio = await db.Folios.IgnoreQueryFilters().FirstAsync(f => f.ReservationId == reservationId, ct);
        var charges = await db.FolioCharges.IgnoreQueryFilters().Where(c => c.FolioId == folio.Id).ToListAsync(ct);
        charges.Count.ShouldBe(1);
        charges[0].Type.ShouldBe(FolioChargeType.RoomNight);
    }

    [Fact]
    public async Task RunNightAudit_TwoOverlappingCallsForTheSameBusinessDate_OnlyOneApplies()
    {
        // Simulates the real race the unique-index guard exists for — e.g. two overlapping
        // background-sweep ticks, or a manual retry landing while a sweep is mid-flight — by firing
        // two audit requests concurrently. A sequential "call it twice" test doesn't exercise this
        // path: RunForPropertyAsync advances CurrentBusinessDate on success, so a second SEQUENTIAL
        // call is legitimately a new date's audit, not a repeat — only two calls racing for the
        // SAME date, which only happens concurrently, hits the AlreadyRun path.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 3, StaffRole.Manager, ct);

        var reservationId = await CreateCheckedInReservationAsync(fixture, checkIn, checkIn.AddDays(2), ct);

        var firstCall = fixture.AuthenticatedClient.PostAsync($"/api/properties/{fixture.PropertyId}/night-audit", null, ct);
        var secondCall = fixture.AuthenticatedClient.PostAsync($"/api/properties/{fixture.PropertyId}/night-audit", null, ct);
        var responses = await Task.WhenAll(firstCall, secondCall);

        var results = await Task.WhenAll(responses.Select(r => r.Content.ReadFromJsonAsync<NightAuditResultDto>(ct)));

        results.Count(r => !r!.AlreadyRun).ShouldBe(1); // exactly one of the two actually ran the audit
        results.Count(r => r!.AlreadyRun).ShouldBe(1); // the other backed off on the unique-index race

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();

        var folio = await db.Folios.IgnoreQueryFilters().FirstAsync(f => f.ReservationId == reservationId, ct);
        var chargeCount = await db.FolioCharges.IgnoreQueryFilters().CountAsync(c => c.FolioId == folio.Id, ct);
        chargeCount.ShouldBe(1); // never double-posted, no matter which of the two committed first

        var auditRunCount = await db.NightAuditRuns.IgnoreQueryFilters()
            .CountAsync(r => r.PropertyId == fixture.PropertyId && r.BusinessDate == checkIn, ct);
        auditRunCount.ShouldBe(1);
    }

    [Fact]
    public async Task RunNightAudit_FlagsConfirmedReservationsThatNeverCheckedIn_AsNoShow()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 3, StaffRole.Manager, ct);

        var noShowReservationId = await CreateConfirmedNoShowCandidateAsync(fixture, checkIn, checkIn.AddDays(1), ct);

        var auditResponse = await fixture.AuthenticatedClient.PostAsync($"/api/properties/{fixture.PropertyId}/night-audit", null, ct);
        var result = await auditResponse.Content.ReadFromJsonAsync<NightAuditResultDto>(ct);
        result!.NoShowsFlagged.ShouldBe(1);

        var reservationResponse = await fixture.AuthenticatedClient.GetFromJsonAsync<ReservationDto>(
            $"/api/reservations/{noShowReservationId}", ct);
        reservationResponse!.Status.ShouldBe(nameof(ReservationStatus.NoShow));
    }

    [Fact]
    public async Task BackgroundSweep_OnlyRunsAuditAfterLocalClockPassesTheRolloverHour()
    {
        // Genuinely exercises the rollover gate in NightAuditBackgroundService.SweepAsync: a fake
        // clock parked before the property's BusinessDateRolloverHour (3, UTC property/timezone
        // here) must leave the business date untouched, and only advancing the same clock past
        // that hour flips the gate and lets the sweep actually run the audit.
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 3, StaffRole.Manager, ct);

        await CreateCheckedInReservationAsync(fixture, checkIn, checkIn.AddDays(2), ct);

        var checkInMidnightUtc = checkIn.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(checkInMidnightUtc.AddHours(1), TimeSpan.Zero)); // 01:00 — before the 03:00 rollover hour

        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var logger = factory.Services.GetRequiredService<ILogger<NightAuditBackgroundService>>();
        var backgroundService = new NightAuditBackgroundService(scopeFactory, logger, fakeTime);

        await backgroundService.SweepAsync(ct);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var property = await db.Properties.IgnoreQueryFilters().FirstAsync(p => p.Id == fixture.PropertyId, ct);
            property.CurrentBusinessDate.ShouldBe(checkIn); // gate held — clock hasn't reached the rollover hour yet

            var runCount = await db.NightAuditRuns.IgnoreQueryFilters()
                .CountAsync(r => r.PropertyId == fixture.PropertyId, ct);
            runCount.ShouldBe(0);
        }

        fakeTime.SetUtcNow(checkInMidnightUtc.AddHours(4)); // 04:00 — now past the rollover hour
        await backgroundService.SweepAsync(ct);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaySphereDbContext>();
            var property = await db.Properties.IgnoreQueryFilters().FirstAsync(p => p.Id == fixture.PropertyId, ct);
            property.CurrentBusinessDate.ShouldBe(checkIn.AddDays(1)); // gate opened — audit ran and rolled the business date forward

            var runCount = await db.NightAuditRuns.IgnoreQueryFilters()
                .CountAsync(r => r.PropertyId == fixture.PropertyId && r.BusinessDate == checkIn, ct);
            runCount.ShouldBe(1);
        }
    }

    [Fact]
    public async Task RunNightAudit_ForUnauthorizedStaffRole_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var checkIn = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        // Default fixture role is Receptionist, below the Manager minimum the endpoint requires.
        var fixture = await ReservationTestFixture.CreateAsync(factory, 3, checkIn, 3, ct);

        var response = await fixture.AuthenticatedClient.PostAsync($"/api/properties/{fixture.PropertyId}/night-audit", null, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
