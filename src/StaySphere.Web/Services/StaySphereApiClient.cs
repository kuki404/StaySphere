using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Web.Services;

/// <summary>
/// Every API call funnels through SendAsync, which attaches the bearer token and retries once on
/// a 401 after a silent refresh — the token attach happens here, in a normally-scoped typed
/// client, rather than in a pooled DelegatingHandler (see Program.cs's comment on why).
/// </summary>
public class StaySphereApiClient(HttpClient http, AuthSession session)
{
    // ---- Auth ----

    public async Task<(AuthResponse? Value, string? Error)> RegisterAsync(RegisterRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/register", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return (auth, null);
    }

    public async Task<(AuthResponse? Value, string? Error)> LoginAsync(LoginRequest request)
    {
        var response = await http.PostAsJsonAsync("api/auth/login", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return (auth, null);
    }

    public Task LogoutAsync() => session.ClearAsync();

    // ---- Properties ----

    public async Task<IReadOnlyList<PropertyDto>?> GetMyPropertiesAsync()
    {
        var response = await SendAsync(HttpMethod.Get, "api/properties/mine");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<PropertyDto>>() : null;
    }

    // ---- Reservations ----

    public async Task<IReadOnlyList<RoomTypeAvailabilityDto>?> GetAvailabilityAsync(Guid propertyId, DateOnly checkIn, DateOnly checkOut)
    {
        var response = await SendAsync(HttpMethod.Get,
            $"api/reservations/availability?propertyId={propertyId}&checkInDate={checkIn:yyyy-MM-dd}&checkOutDate={checkOut:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<RoomTypeAvailabilityDto>>() : null;
    }

    public async Task<(ReservationDto? Value, string? Error)> CreateReservationAsync(CreateReservationRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, "api/reservations", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<ReservationDto>(), null);
    }

    public async Task<FrontDeskSummaryDto?> GetFrontDeskSummaryAsync(Guid propertyId, DateOnly businessDate)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/reservations/front-desk?propertyId={propertyId}&businessDate={businessDate:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<FrontDeskSummaryDto>() : null;
    }

    public async Task<PagedResult<ReservationSummaryDto>?> ListReservationsAsync(
        Guid propertyId, string? status = null, DateOnly? checkInFrom = null, DateOnly? checkInTo = null,
        string? search = null, int page = 1, int pageSize = 20)
    {
        var url = $"api/reservations?propertyId={propertyId}&page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(status))
        {
            url += $"&status={Uri.EscapeDataString(status)}";
        }
        if (checkInFrom is not null)
        {
            url += $"&checkInFrom={checkInFrom:yyyy-MM-dd}";
        }
        if (checkInTo is not null)
        {
            url += $"&checkInTo={checkInTo:yyyy-MM-dd}";
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            url += $"&search={Uri.EscapeDataString(search)}";
        }

        var response = await SendAsync(HttpMethod.Get, url);
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<PagedResult<ReservationSummaryDto>>() : null;
    }

    public async Task<ReservationDto?> GetReservationAsync(Guid id)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/reservations/{id}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<ReservationDto>() : null;
    }

    public async Task<IReadOnlyList<AssignableRoomDto>?> GetAssignableRoomsAsync(Guid reservationId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/reservations/{reservationId}/assignable-rooms");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<AssignableRoomDto>>() : null;
    }

    public async Task<(ReservationDto? Value, string? Error)> AssignRoomAsync(Guid reservationId, Guid roomId)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/reservations/{reservationId}/room-assignment", new AssignRoomRequest(roomId));
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<ReservationDto>(), null);
    }

    public Task<bool> ConfirmReservationAsync(Guid id) => PostActionAsync($"api/reservations/{id}/confirm");
    public Task<bool> CheckInReservationAsync(Guid id) => PostActionAsync($"api/reservations/{id}/check-in");
    public Task<bool> CheckOutReservationAsync(Guid id) => PostActionAsync($"api/reservations/{id}/check-out");
    public Task<bool> CancelReservationAsync(Guid id) => PostActionAsync($"api/reservations/{id}/cancel");

    // ---- Housekeeping ----

    public async Task<IReadOnlyList<RoomStatusDto>?> GetRoomStatusBoardAsync(Guid propertyId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/housekeeping/rooms/status?propertyId={propertyId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<RoomStatusDto>>() : null;
    }

    public async Task<(bool Success, string? Error)> AdvanceRoomStatusAsync(Guid roomId, string nextStatus)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/housekeeping/rooms/{roomId}/status", new AdvanceHousekeepingStatusRequest(nextStatus));
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadErrorAsync(response));
    }

    public async Task<IReadOnlyList<HousekeepingTaskDto>?> GetHousekeepingTasksAsync(Guid propertyId, DateOnly date)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/housekeeping/tasks?propertyId={propertyId}&date={date:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<HousekeepingTaskDto>>() : null;
    }

    public Task<bool> CompleteHousekeepingTaskAsync(Guid taskId) => PostActionAsync($"api/housekeeping/tasks/{taskId}/complete");

    public async Task<(HousekeepingTaskDto? Value, string? Error)> CreateHousekeepingTaskAsync(CreateHousekeepingTaskRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, "api/housekeeping/tasks", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<HousekeepingTaskDto>(), null);
    }

    // ---- Maintenance ----

    public async Task<IReadOnlyList<MaintenanceTicketDto>?> GetOpenMaintenanceTicketsAsync(Guid propertyId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/maintenance/tickets?propertyId={propertyId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<MaintenanceTicketDto>>() : null;
    }

    public async Task<(bool Success, string? Error)> CreateMaintenanceTicketAsync(CreateMaintenanceTicketRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, "api/maintenance/tickets", request);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadErrorAsync(response));
    }

    public Task<bool> AssignMaintenanceTicketAsync(Guid ticketId, Guid userId) =>
        PostActionAsync($"api/maintenance/tickets/{ticketId}/assign/{userId}");

    public Task<bool> ResolveMaintenanceTicketAsync(Guid ticketId) => PostActionAsync($"api/maintenance/tickets/{ticketId}/resolve");

    // ---- Scheduling ----

    public async Task<IReadOnlyList<EmployeeDto>?> GetEmployeesAsync(Guid propertyId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/scheduling/employees?propertyId={propertyId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<EmployeeDto>>() : null;
    }

    public async Task<IReadOnlyList<ShiftDto>?> GetShiftsForWeekAsync(Guid propertyId, DateOnly weekStart)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/scheduling/shifts?propertyId={propertyId}&weekStart={weekStart:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<ShiftDto>>() : null;
    }

    public async Task<(bool Success, string? Error)> CreateShiftAsync(CreateShiftRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, "api/scheduling/shifts", request);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadErrorAsync(response));
    }

    public Task<bool> CancelShiftAsync(Guid shiftId) => PostActionAsync($"api/scheduling/shifts/{shiftId}/cancel");

    public async Task<IReadOnlyList<LabourCostDto>?> GetLabourCostAsync(Guid propertyId, DateOnly weekStart)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/scheduling/labour-cost?propertyId={propertyId}&weekStart={weekStart:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<IReadOnlyList<LabourCostDto>>() : null;
    }

    public async Task<EmployeeDto?> GetMyEmployeeAsync(Guid propertyId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/scheduling/employees/me?propertyId={propertyId}");
        return response.IsSuccessStatusCode ? await ReadJsonOrNullAsync<EmployeeDto>(response) : null;
    }

    public async Task<TimeEntryDto?> GetOpenTimeEntryAsync(Guid employeeId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/scheduling/time-entries/open?employeeId={employeeId}");
        return response.IsSuccessStatusCode ? await ReadJsonOrNullAsync<TimeEntryDto>(response) : null;
    }

    public async Task<(TimeEntryDto? Value, string? Error)> ClockInAsync(Guid employeeId)
    {
        var response = await SendAsync(HttpMethod.Post, "api/scheduling/time-entries/clock-in", new ClockInRequest(employeeId, null));
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<TimeEntryDto>(), null);
    }

    public async Task<(TimeEntryDto? Value, string? Error)> ClockOutAsync(Guid timeEntryId)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/scheduling/time-entries/{timeEntryId}/clock-out");
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<TimeEntryDto>(), null);
    }

    // ---- Folios / Payments ----

    public async Task<FolioDto?> GetFolioAsync(Guid folioId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/folios/{folioId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<FolioDto>() : null;
    }

    public async Task<FolioDto?> GetFolioByReservationAsync(Guid reservationId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/folios/by-reservation/{reservationId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<FolioDto>() : null;
    }

    public async Task<(bool Success, string? Error)> AddChargeAsync(AddChargeRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/folios/{request.FolioId}/charges", request);
        return response.IsSuccessStatusCode ? (true, null) : (false, await ReadErrorAsync(response));
    }

    public async Task<(PaymentDto? Value, string? Error)> TakePaymentAsync(TakePaymentRequest request, string idempotencyKey)
    {
        var response = await SendAsync(
            HttpMethod.Post, $"api/folios/{request.FolioId}/payments", request,
            extraHeaders: [new KeyValuePair<string, string>("Idempotency-Key", idempotencyKey)]);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<PaymentDto>(), null);
    }

    public async Task<(PaymentDto? Value, string? Error)> RefundPaymentAsync(Guid paymentId, decimal amount)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/folios/payments/{paymentId}/refund", new RefundRequest(amount));
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<PaymentDto>(), null);
    }

    // ---- Night audit ----

    public async Task<(NightAuditResultDto? Value, string? Error)> RunNightAuditAsync(Guid propertyId)
    {
        var response = await SendAsync(HttpMethod.Post, $"api/properties/{propertyId}/night-audit");
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<NightAuditResultDto>(), null);
    }

    // ---- Reports ----

    public async Task<OccupancyReportDto?> GetOccupancySummaryAsync(Guid propertyId, DateOnly from, DateOnly to)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/properties/{propertyId}/reports/occupancy?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<OccupancyReportDto>() : null;
    }

    /// <summary>
    /// Fetched through the normal authenticated pipeline rather than a plain &lt;a href&gt; link —
    /// the export endpoint is Accountant-gated and a static link can't carry a bearer token. The
    /// caller passes the bytes to the downloadFileFromBytes JS interop to trigger a browser save.
    /// </summary>
    public async Task<byte[]?> DownloadOccupancyCsvAsync(Guid propertyId, DateOnly from, DateOnly to)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/properties/{propertyId}/reports/occupancy/export?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
        return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync() : null;
    }

    // ---- Guests ----

    public async Task<PagedResult<GuestSummaryDto>?> SearchGuestsAsync(Guid propertyId, string? search = null, int page = 1, int pageSize = 20)
    {
        var url = $"api/guests?propertyId={propertyId}&page={page}&pageSize={pageSize}";
        if (!string.IsNullOrWhiteSpace(search))
        {
            url += $"&search={Uri.EscapeDataString(search)}";
        }

        var response = await SendAsync(HttpMethod.Get, url);
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<PagedResult<GuestSummaryDto>>() : null;
    }

    public async Task<GuestProfileDto?> GetGuestProfileAsync(Guid propertyId, Guid guestId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/guests/{guestId}?propertyId={propertyId}");
        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<GuestProfileDto>() : null;
    }

    public async Task<(GuestProfileDto? Value, string? Error)> UpdateGuestAsync(Guid guestId, UpdateGuestRequest request)
    {
        var response = await SendAsync(HttpMethod.Put, $"api/guests/{guestId}", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<GuestProfileDto>(), null);
    }

    // ---- Inventory ----

    public async Task<(AdjustAllotmentResultDto? Value, string? Error)> AdjustAllotmentAsync(AdjustAllotmentRequest request)
    {
        var response = await SendAsync(HttpMethod.Post, "api/inventory/allotment", request);
        if (!response.IsSuccessStatusCode)
        {
            return (null, await ReadErrorAsync(response));
        }

        return (await response.Content.ReadFromJsonAsync<AdjustAllotmentResultDto>(), null);
    }

    // ---- Internals ----

    private async Task<bool> PostActionAsync(string url)
    {
        var response = await SendAsync(HttpMethod.Post, url);
        return response.IsSuccessStatusCode;
    }

    /// <summary>
    /// A request message can only be sent once, so a retry-on-401 needs to rebuild it — including
    /// any caller-supplied headers (e.g. Idempotency-Key), which is why those are threaded through
    /// explicitly here rather than added directly to a single HttpRequestMessage the caller passes
    /// in: that message would be exhausted after the first attempt and silently drop the header
    /// on retry, turning an idempotent payment retry into a non-idempotent one.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, object? body = null, IReadOnlyList<KeyValuePair<string, string>>? extraHeaders = null)
    {
        var response = await SendOnceAsync(method, url, body, extraHeaders);

        if (response.StatusCode == HttpStatusCode.Unauthorized && session.Current is not null)
        {
            var refreshed = await TryRefreshAsync();
            if (refreshed)
            {
                response = await SendOnceAsync(method, url, body, extraHeaders);
            }
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        HttpMethod method, string url, object? body, IReadOnlyList<KeyValuePair<string, string>>? extraHeaders)
    {
        var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (session.Current is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.Current.AccessToken);
        }

        if (extraHeaders is not null)
        {
            foreach (var (key, value) in extraHeaders)
            {
                request.Headers.Add(key, value);
            }
        }

        return await http.SendAsync(request);
    }

    private async Task<bool> TryRefreshAsync()
    {
        if (session.Current is null)
        {
            return false;
        }

        var response = await http.PostAsJsonAsync("api/auth/refresh", new RefreshRequest(session.Current.RefreshToken));
        if (!response.IsSuccessStatusCode)
        {
            await session.ClearAsync();
            return false;
        }

        var refreshed = await response.Content.ReadFromJsonAsync<AuthResponse>();
        await session.SetAsync(refreshed!);
        return true;
    }

    /// <summary>
    /// TypedResults.Ok(null) writes an empty response body, not the literal JSON "null" —
    /// ReadFromJsonAsync&lt;T&gt; throws JsonException on an empty body instead of returning
    /// default(T), which is exactly the shape GetMyEmployeeAsync/GetOpenTimeEntryAsync hit for a
    /// user with no Employee row / no open time entry.
    /// </summary>
    private static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new(JsonSerializerDefaults.Web);

    private static async Task<T?> ReadJsonOrNullAsync<T>(HttpResponseMessage response)
    {
        // JsonSerializerOptions.Web (not the parameterless default) — the API serializes with
        // camelCase property names, and a bare `new JsonSerializerOptions()` is case-sensitive,
        // so it silently produced a default-valued DTO (Id == Guid.Empty) instead of throwing,
        // which then failed downstream lookups with a confusing "not found" instead of a
        // deserialization error.
        var body = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(body) ? default : JsonSerializer.Deserialize<T>(body, CaseInsensitiveJsonOptions);
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Dictionary<string, object>>();
            if (problem is not null && (problem.TryGetValue("title", out var title) || problem.TryGetValue("error", out title)))
            {
                return title.ToString() ?? "Request failed.";
            }
        }
        catch
        {
            // Fall through — the body wasn't JSON we recognize.
        }

        return $"Request failed with status {(int)response.StatusCode}.";
    }
}
