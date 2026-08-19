namespace StaySphere.Application.Dtos;

public record PropertyDto(Guid Id, string Name, string Currency, DateOnly CurrentBusinessDate);
