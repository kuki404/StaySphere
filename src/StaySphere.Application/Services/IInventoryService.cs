using StaySphere.Application.Common;
using StaySphere.Application.Dtos;

namespace StaySphere.Application.Services;

public interface IInventoryService
{
    /// <summary>Creates missing RoomTypeInventory rows through ToDate (allotment defaulting to the room type's current in-service room count) and applies Delta to every row — existing or new — in the range.</summary>
    Task<Result<AdjustAllotmentResultDto>> AdjustAllotmentAsync(AdjustAllotmentRequest request, CancellationToken ct = default);
}
