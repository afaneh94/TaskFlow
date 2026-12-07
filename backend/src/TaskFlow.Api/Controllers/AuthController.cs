using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskFlow.Api.Extensions;
using TaskFlow.Application.Features.Auth;

namespace TaskFlow.Api.Controllers;

/// <summary>
/// Access tokens (short-lived JWT) are returned in the body and kept in memory by the SPA. Refresh tokens are opaque,
/// rotated on every use and only ever sent as an HttpOnly, Secure, SameSite=Strict cookie scoped to this controller's
/// path, so JavaScript (and therefore XSS) can't read them and other endpoints never receive them.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth")]
[Produces("application/json")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    public const string RefreshCookieName = "taskflow_refresh";

    /// <summary>Creates an account, returns an access token and sets the refresh-token cookie.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.AuthRateLimitPolicy)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct)
    {
        var result = await authService.RegisterAsync(request, ct);
        SetRefreshCookie(result);
        return CreatedAtAction(nameof(Me), new { version = "1" }, result.Response);
    }

    /// <summary>Exchanges email and password for an access token and sets the refresh-token cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.AuthRateLimitPolicy)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        SetRefreshCookie(result);
        return Ok(result.Response);
    }

    /// <summary>
    /// Rotates the refresh-token cookie and returns a new access token. Replaying an already-rotated token revokes
    /// the whole token family (all sessions descended from that sign-in).
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.AuthRateLimitPolicy)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
    {
        try
        {
            var result = await authService.RefreshAsync(Request.Cookies[RefreshCookieName], ct);
            SetRefreshCookie(result);
            return Ok(result.Response);
        }
        catch (Application.Common.Exceptions.UnauthorizedException)
        {
            // A dead cookie is useless to keep around.
            DeleteRefreshCookie();
            throw;
        }
    }

    /// <summary>Revokes the current session's refresh tokens and clears the cookie. Idempotent.</summary>
    /// <remarks>Anonymous on purpose: signing out must work even after the access token has expired.</remarks>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await authService.LogoutAsync(Request.Cookies[RefreshCookieName], ct);
        DeleteRefreshCookie();
        return NoContent();
    }

    /// <summary>Returns the authenticated user.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) =>
        Ok(await authService.GetCurrentUserAsync(ct));

    private void SetRefreshCookie(AuthResult result) =>
        Response.Cookies.Append(RefreshCookieName, result.RefreshToken, CookieOptions(result.RefreshTokenExpiresAtUtc));

    private void DeleteRefreshCookie() =>
        Response.Cookies.Delete(RefreshCookieName, CookieOptions(expires: null));

    private CookieOptions CookieOptions(DateTime? expires) => new()
    {
        HttpOnly = true,
        // Browsers treat http://localhost as a secure context, so this works in local development too.
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = $"/api/v{HttpContext.GetRequestedApiVersion()?.MajorVersion ?? 1}/auth",
        Expires = expires,
        IsEssential = true
    };
}
