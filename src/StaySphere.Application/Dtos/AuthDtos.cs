using System.ComponentModel.DataAnnotations;

namespace StaySphere.Application.Dtos;

public record RegisterRequest(
    [Required, StringLength(200, MinimumLength = 1)] string TenantName,
    [Required, StringLength(200, MinimumLength = 1)] string DisplayName,
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(100, MinimumLength = 12)] string Password);

public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

public record RefreshRequest([Required] string RefreshToken);

public record AuthResponse(
    string AccessToken, DateTime AccessTokenExpiresAtUtc, string RefreshToken,
    Guid UserId, Guid TenantId, string DisplayName);
