namespace StaySphere.Application.Abstractions;

public record TokenSubject(Guid UserId, Guid TenantId, string Email, string DisplayName);

public record AccessToken(string Value, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(TokenSubject subject);

    /// <summary>Returns the raw token to hand to the client and its hash to persist — the raw value is never stored.</summary>
    (string RawToken, string TokenHash) CreateRefreshToken();

    string HashRefreshToken(string rawToken);
}
