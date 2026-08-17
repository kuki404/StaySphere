using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IHousekeepingService
{
    Task<Result<HousekeepingTaskDto>> CreateTaskAsync(CreateHousekeepingTaskRequest request, CancellationToken ct = default);

    Task<IReadOnlyList<HousekeepingTaskDto>> GetTasksAsync(Guid propertyId, DateOnly date, CancellationToken ct = default);

    Task<Result> CompleteTaskAsync(Guid taskId, CancellationToken ct = default);

    Task<IReadOnlyList<RoomStatusDto>> GetRoomStatusBoardAsync(Guid propertyId, CancellationToken ct = default);

    /// <summary>Broadcasts RoomStatusChanged to the property's HousekeepingHub group on success.</summary>
    Task<Result> AdvanceRoomStatusAsync(Guid roomId, string nextStatus, CancellationToken ct = default);
}
