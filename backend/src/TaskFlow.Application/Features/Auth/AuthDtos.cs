namespace TaskFlow.Application.Features.Auth;

public sealed record RegisterRequest(string Email, string DisplayName, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record UserDto(int Id, string Email, string DisplayName);

public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);
