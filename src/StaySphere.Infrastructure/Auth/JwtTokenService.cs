using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using StaySphere.Application.Abstractions;

namespace StaySphere.Infrastructure.Auth;

/// <summary>
/// Self-issued JWTs on top of ASP.NET Core Identity's password store — no external IdP, works
/// fully offline. Pinned to HmacSha256 (see Program.cs's fail-fast check on Jwt:Secret length)
/// per dotnet-auth's hardening guidance: ValidateIssuerSigningKey alone doesn't constrain which
/// algorithm a token claims, so the validation side pins ValidAlgorithms explicitly too.
/// </summary>
public class JwtTokenService(IConfiguration configuration, TimeProvider timeProvider) : ITokenService
{
    public AccessToken CreateAccessToken(TokenSubject subject)
    {
        var minutes = int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var m) ? m : 15;
        var expiresAtUtc = timeProvider.GetUtcNow().UtcDateTime.AddMinutes(minutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, subject.UserId.ToString()),
            new(JwtRegisteredClaimNames.Email, subject.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("tenant_id", subject.TenantId.ToString()),
            new("display_name", subject.DisplayName)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(GetSigningKey()));
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAtUtc,
            Issuer = configuration["Jwt:Issuer"],
            Audience = configuration["Jwt:Audience"],
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };

        var handler = new JsonWebTokenHandler();
        return new AccessToken(handler.CreateToken(descriptor), expiresAtUtc);
    }

    public (string RawToken, string TokenHash) CreateRefreshToken()
    {
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        return (rawToken, HashRefreshToken(rawToken));
    }

    public string HashRefreshToken(string rawToken) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    private string GetSigningKey()
    {
        var secret = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException("Jwt:Secret must be at least 32 characters (256 bits) long.");
        }

        return secret;
    }
}
