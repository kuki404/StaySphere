namespace StaySphere.Application.Dtos;

public record NightAuditResultDto(Guid PropertyId, DateOnly BusinessDate, int RoomChargesPosted, int NoShowsFlagged, bool AlreadyRun);
