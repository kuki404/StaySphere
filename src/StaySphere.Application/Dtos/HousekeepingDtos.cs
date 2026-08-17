using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

public record CreateHousekeepingTaskRequest(
    [Required] Guid PropertyId, [Required] Guid RoomId, [Required] DateOnly Date,
    [Required] string TaskType, Guid? AssignedToUserId);

public record HousekeepingTaskDto(
    Guid Id, Guid RoomId, string RoomNumber, DateOnly Date, string TaskType, bool IsCompleted, Guid? AssignedToUserId);

public record RoomStatusDto(Guid Id, string Number, int Floor, string HousekeepingStatus, bool IsOutOfOrder, string? OutOfOrderReason);

public record AdvanceHousekeepingStatusRequest([Required] string NextStatus);
