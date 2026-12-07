namespace TaskFlow.Domain.Entities;

/// <summary>
/// One link in a refresh-token rotation chain. Only a SHA-256 hash of the token is stored, so a database leak does not
/// yield usable tokens. All tokens descended from one sign-in share a <see cref="FamilyId"/>; presenting an already
/// rotated token revokes the whole family (reuse detection).
/// </summary>
public class RefreshToken
{
    public long Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;
    public Guid FamilyId { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? RevokedReason { get; set; }
    public long? ReplacedByTokenId { get; set; }
    public RefreshToken? ReplacedBy { get; set; }

    public bool IsRevoked => RevokedAtUtc is not null;

    public void Revoke(DateTime nowUtc, string reason)
    {
        RevokedAtUtc ??= nowUtc;
        RevokedReason ??= reason;
    }
}
