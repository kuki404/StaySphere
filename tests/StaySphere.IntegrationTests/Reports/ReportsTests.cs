using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;
using StaySphere.Domain.Enums;
using StaySphere.IntegrationTests.Reservations;

namespace StaySphere.IntegrationTests.Reports;

[Collection("Integration")]
public class ReportsTests(StaySphereWebApplicationFactory factory)
{
    [Fact]
    public async Task GetOccupancySummary_ComputesOccupancyAdrAndRevPar()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var from = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var to = from.AddDays(2);
        // Allotment 4 across 2 nights = 8 room-nights available.
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 4, from, nightCount: 2, StaffRole.Accountant, ct);

        // Book 1 room for both nights at the fixture's 100 EUR/night base rate: 2 room-nights sold, 200 EUR revenue.
        var createRequest = new CreateReservationRequest(
            fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, from, to, RoomCount: 1,
            "Report", "Guest", $"report-{Guid.NewGuid():N}@test.local");
        var createResponse = await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);
        createResponse.StatusCode.ShouldBe(HttpStatusCode.Created);

        var report = await fixture.AuthenticatedClient.GetFromJsonAsync<OccupancyReportDto>(
            $"/api/properties/{fixture.PropertyId}/reports/occupancy?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", ct);

        report!.RoomNightsAvailable.ShouldBe(8); // 4 allotment x 2 nights
        report.RoomNightsSold.ShouldBe(2); // 1 room x 2 nights
        report.OccupancyPercent.ShouldBe(25.0m); // 2/8
        report.Adr.ShouldBe(100m); // 200 revenue / 2 room-nights sold
        report.RevPar.ShouldBe(25m); // 200 revenue / 8 room-nights available
    }

    [Fact]
    public async Task ExportDailyOccupancyCsv_StreamsOneRowPerDay()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var from = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var to = from.AddDays(3);
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 4, from, nightCount: 3, StaffRole.Accountant, ct);

        var response = await fixture.AuthenticatedClient.GetAsync(
            $"/api/properties/{fixture.PropertyId}/reports/occupancy/export?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");

        var csv = await response.Content.ReadAsStringAsync(ct);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines[0].ShouldBe("Date,Available,Sold,OccupancyPercent,Revenue");
        lines.Length.ShouldBe(4); // header + 3 days
    }

    /// <summary>
    /// Regression coverage for a real bug found only through manual/browser testing: on a host
    /// whose default culture uses a comma as the decimal separator (verified on the developer's
    /// own machine — e.g. hr-HR), interpolating a decimal straight into the CSV line produced
    /// values like "16,7" — silently inserting an extra field into a COMMA-separated row and
    /// corrupting the file structure without throwing. No test caught it because
    /// WebApplicationFactory's test host inherits whatever culture the test process starts under,
    /// which is invariant/en-US in CI — so this test deliberately forces a comma-decimal culture
    /// onto new threads for its duration to reproduce the exact condition that exposed the bug.
    /// </summary>
    [Fact]
    public async Task ExportDailyOccupancyCsv_UsesInvariantCulture_EvenWhenServerCultureUsesCommaDecimals()
    {
        var originalCulture = CultureInfo.DefaultThreadCurrentCulture;
        CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("hr-HR");

        try
        {
            await factory.ResetDatabaseAsync();
            var ct = TestContext.Current.CancellationToken;
            var from = DateOnly.FromDateTime(DateTime.UtcNow.Date);
            var to = from.AddDays(1);
            var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 3, from, nightCount: 1, StaffRole.Accountant, ct);

            var createRequest = new CreateReservationRequest(
                fixture.PropertyId, fixture.RoomTypeId, fixture.RatePlanId, from, to, RoomCount: 1,
                "Report", "Guest", $"report-{Guid.NewGuid():N}@test.local");
            await fixture.AuthenticatedClient.PostAsJsonAsync("/api/reservations", createRequest, ct);

            var response = await fixture.AuthenticatedClient.GetAsync(
                $"/api/properties/{fixture.PropertyId}/reports/occupancy/export?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", ct);
            var csv = await response.Content.ReadAsStringAsync(ct);

            var dataLine = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1];
            var fields = dataLine.Split(',');
            fields.Length.ShouldBe(5, $"row should have exactly 5 comma-separated fields, got: \"{dataLine}\"");
            fields[3].ShouldContain("."); // OccupancyPercent (33.3) must use a period, not a comma
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentCulture = originalCulture;
        }
    }

    [Fact]
    public async Task GetOccupancySummary_ForUnauthorizedStaffRole_ReturnsForbidden()
    {
        await factory.ResetDatabaseAsync();
        var ct = TestContext.Current.CancellationToken;
        var from = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        // Default fixture role is Receptionist, below the Accountant minimum reports require.
        var fixture = await ReservationTestFixture.CreateAsync(factory, allotment: 2, from, nightCount: 1, ct);

        var response = await fixture.AuthenticatedClient.GetAsync(
            $"/api/properties/{fixture.PropertyId}/reports/occupancy?from={from:yyyy-MM-dd}&to={from.AddDays(1):yyyy-MM-dd}", ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
