namespace StaySphere.Application.Dtos;

public record EmployeeDto(Guid Id, string DisplayName, string Position, decimal HourlyRate, string Currency);
