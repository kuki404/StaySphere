using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using StaySphere.Application.Common;
using StaySphere.Application.Dtos;
using StaySphere.Application.Services;
using StaySphere.Domain.Entities;
using StaySphere.Domain.Enums;
using StaySphere.Domain.Exceptions;
using StaySphere.Infrastructure.Hubs;
using StaySphere.Infrastructure.Persistence;

namespace StaySphere.Infrastructure.Services;

public class HousekeepingService(StaySphereDbContext db, IHubContext<HousekeepingHub> hubContext) : IHousekeepingService
{
    public async Task<Result<HousekeepingTaskDto>> CreateTaskAsync(CreateHousekeepingTaskRequest request, CancellationToken ct = default)
    {
        if (!Enum.TryParse<HousekeepingTaskType>(request.TaskType, out var taskType))
        {
            return Result<HousekeepingTaskDto>.Failure("Invalid task type.");
        }

        var room = await db.Rooms.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == request.RoomId && r.PropertyId == request.PropertyId, ct);
        if (room is null)
        {
            return Result<HousekeepingTaskDto>.Failure("Room not found for this property.", ResultErrorType.NotFound);
        }

        var task = HousekeepingTask.Create(
            room.TenantId, request.PropertyId, request.RoomId, request.Date, taskType, request.AssignedToUserId);
        db.HousekeepingTasks.Add(task);
        await db.SaveChangesAsync(ct);

        return Result<HousekeepingTaskDto>.Success(ToDto(task, room.Number));
    }

    public async Task<IReadOnlyList<HousekeepingTaskDto>> GetTasksAsync(Guid propertyId, DateOnly date, CancellationToken ct = default) =>
        await db.HousekeepingTasks.AsNoTracking()
            .Where(t => t.PropertyId == propertyId && t.Date == date)
            .Join(db.Rooms, t => t.RoomId, r => r.Id, (t, r) => new HousekeepingTaskDto(
                t.Id, t.RoomId, r.Number, t.Date, t.Type.ToString(), t.IsCompleted, t.AssignedToUserId))
            .ToListAsync(ct);

    public async Task<Result> CompleteTaskAsync(Guid taskId, CancellationToken ct = default)
    {
        var task = await db.HousekeepingTasks.FirstOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null)
        {
            return Result.Failure("Housekeeping task not found.", ResultErrorType.NotFound);
        }

        try
        {
            task.Complete();
        }
        catch (DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<IReadOnlyList<RoomStatusDto>> GetRoomStatusBoardAsync(Guid propertyId, CancellationToken ct = default) =>
        await db.Rooms.AsNoTracking()
            .Where(r => r.PropertyId == propertyId)
            .OrderBy(r => r.Floor).ThenBy(r => r.Number)
            .Select(r => new RoomStatusDto(r.Id, r.Number, r.Floor, r.HousekeepingStatus.ToString(), r.IsOutOfOrder, r.OutOfOrderReason))
            .ToListAsync(ct);

    public async Task<Result> AdvanceRoomStatusAsync(Guid roomId, string nextStatus, CancellationToken ct = default)
    {
        if (!Enum.TryParse<HousekeepingStatus>(nextStatus, out var status))
        {
            return Result.Failure("Invalid housekeeping status.");
        }

        var room = await db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);
        if (room is null)
        {
            return Result.Failure("Room not found.", ResultErrorType.NotFound);
        }

        try
        {
            room.AdvanceHousekeeping(status);
        }
        catch (DomainException ex)
        {
            return Result.Failure(ex.Message, ResultErrorType.Conflict);
        }

        await db.SaveChangesAsync(ct);

        // Broadcast after the write commits, never before — a client reacting to this event and
        // immediately re-fetching must see the new state, not a race against an in-flight save.
        await hubContext.Clients.Group(HousekeepingHubGroups.ForProperty(room.PropertyId))
            .SendAsync("RoomStatusChanged", room.Id, room.HousekeepingStatus.ToString(), ct);

        return Result.Success();
    }

    private static HousekeepingTaskDto ToDto(HousekeepingTask task, string roomNumber) =>
        new(task.Id, task.RoomId, roomNumber, task.Date, task.Type.ToString(), task.IsCompleted, task.AssignedToUserId);
}
