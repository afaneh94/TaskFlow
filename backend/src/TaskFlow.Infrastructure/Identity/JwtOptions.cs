using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Infrastructure.Identity;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; init; } = string.Empty;
    [Required] public string Audience { get; init; } = string.Empty;

    /// <summary>HMAC-SHA256 signing key; must be at least 32 characters. Never commit a real key.</summary>
    [Required, MinLength(32)] public string SigningKey { get; init; } = string.Empty;

    /// <summary>Short-lived on purpose: sessions are extended with rotating refresh tokens.</summary>
    [Range(1, 1440)] public int AccessTokenMinutes { get; init; } = 15;
}
