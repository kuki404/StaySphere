using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

public record CreateMaintenanceTicketRequest(
    [Required] Guid PropertyId, Guid? RoomId, [StringLength(200)] string? Area,
    [Required, StringLength(2000, MinimumLength = 1)] string Description,
    [Required] string Priority, bool MakesRoomUnusable);

public record MaintenanceTicketDto(
    Guid Id, Guid PropertyId, Guid? RoomId, string? Area, string Description,
    string Priority, string Status, bool MakesRoomUnusable, Guid? AssignedToUserId);
