using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

public record CreateShiftRequest(
    [Required] Guid PropertyId, [Required] Guid EmployeeId, [Required] DateTime StartUtc,
    [Required] DateTime EndUtc, [Required, StringLength(100, MinimumLength = 1)] string Position);

public record ShiftDto(
    Guid Id, Guid EmployeeId, string EmployeeDisplayName, DateTime StartUtc, DateTime EndUtc,
    string Position, string Status, double ScheduledHours);

public record ClockInRequest([Required] Guid EmployeeId, Guid? ShiftId);

public record TimeEntryDto(Guid Id, Guid EmployeeId, DateTime ClockInUtc, DateTime? ClockOutUtc, bool IsApproved, double? ActualHours);

public record LabourCostDto(Guid EmployeeId, string EmployeeDisplayName, double TotalHours, decimal TotalCost, string Currency);
