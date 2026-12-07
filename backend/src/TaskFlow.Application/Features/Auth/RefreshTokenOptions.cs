using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Application.Features.Auth;

/// <summary>Bound from the <c>Jwt</c> section alongside the access-token settings.</summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "Jwt";

    [Range(1, 90)] public int RefreshTokenDays { get; init; } = 7;
}
