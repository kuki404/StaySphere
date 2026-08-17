namespace StaySphere.Domain.Entities;

/// <summary>
/// A long-lived bearer credential, treated like a password: never stored in plaintext (only its
/// SHA-256 hash is persisted — see JwtTokenService.HashRefreshToken), rotated on every use, and
/// reuse of an already-rotated token revokes the entire family it descended from. This is
/// BookIt/TaskFlow/ShopSphere's proven refresh-token design, unchanged here.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid UserId { get; private set; }
    public Guid FamilyId { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RefreshToken()
    {
        // EF Core materialization constructor.
    }

    public static RefreshToken CreateNewFamily(Guid userId, string tokenHash, TimeSpan lifetime) => new()
    {
        Id = Guid.NewGuid(),
        TokenHash = tokenHash,
        UserId = userId,
        FamilyId = Guid.NewGuid(),
        ExpiresAtUtc = DateTime.UtcNow.Add(lifetime),
        CreatedAtUtc = DateTime.UtcNow
    };

    public static RefreshToken CreateInFamily(Guid userId, Guid familyId, string tokenHash, TimeSpan lifetime) => new()
    {
        Id = Guid.NewGuid(),
        TokenHash = tokenHash,
        UserId = userId,
        FamilyId = familyId,
        ExpiresAtUtc = DateTime.UtcNow.Add(lifetime),
        CreatedAtUtc = DateTime.UtcNow
    };

    public bool IsActive => RevokedAtUtc is null && ExpiresAtUtc > DateTime.UtcNow;

    /// <summary>Marks this token dead and records what replaced it — called on every successful refresh (rotation).</summary>
    public void Revoke(Guid? replacedByTokenId = null)
    {
        RevokedAtUtc = DateTime.UtcNow;
        ReplacedByTokenId = replacedByTokenId;
    }
}
