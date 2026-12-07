namespace TaskFlow.Application.Features.Auth;

public sealed record RegisterRequest(string Email, string DisplayName, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record UserDto(int Id, string Email, string DisplayName);

/// <summary>Response body of login/register/refresh. The refresh token is never in the body (HttpOnly cookie).</summary>
public sealed record AuthResponse(string AccessToken, DateTime ExpiresAtUtc, UserDto User);

/// <summary>Service result: the body for the client plus the raw refresh token for the API to put in a cookie.</summary>
public sealed record AuthResult(AuthResponse Response, string RefreshToken, DateTime RefreshTokenExpiresAtUtc);
