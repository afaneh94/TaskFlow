using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskFlow.Application.Common.Diagnostics;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Domain.Entities;

namespace TaskFlow.Application.Features.Auth;

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken ct = default);

    /// <summary>Rotates a refresh token: the presented token is revoked and a new one in the same family is issued.</summary>
    Task<AuthResult> RefreshAsync(string? refreshToken, CancellationToken ct = default);

    /// <summary>Revokes every active token in the presented token's family (this sign-in session).</summary>
    Task LogoutAsync(string? refreshToken, CancellationToken ct = default);

    Task<UserDto> GetCurrentUserAsync(CancellationToken ct = default);
}

public sealed class AuthService(
    IApplicationDbContext db,
    IPasswordHasher passwordHasher,
    IJwtTokenGenerator tokenGenerator,
    ICurrentUserService currentUser,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IOptions<RefreshTokenOptions> refreshOptions,
    TimeProvider clock,
    TaskFlowMetrics metrics,
    ILogger<AuthService> logger) : IAuthService
{
    private const string InvalidRefreshToken = "The session has expired. Please sign in again.";

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        await registerValidator.ValidateAndThrowAsync(request, ct);

        var email = NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new ConflictException("An account with this email already exists.");
        }

        var user = new User
        {
            Email = email,
            DisplayName = request.DisplayName.Trim(),
            PasswordHash = passwordHasher.Hash(request.Password)
        };

        db.Users.Add(user);
        var refresh = AddRefreshToken(user, Guid.NewGuid());
        await db.SaveChangesAsync(ct);

        return CreateResult(user, refresh);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        await loginValidator.ValidateAndThrowAsync(request, ct);

        var email = NormalizeEmail(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        // Same message for unknown email and wrong password to avoid account enumeration.
        if (user is null || !passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedException("Invalid email or password.");
        }

        var refresh = AddRefreshToken(user, Guid.NewGuid());
        await db.SaveChangesAsync(ct);

        return CreateResult(user, refresh);
    }

    public async Task<AuthResult> RefreshAsync(string? refreshToken, CancellationToken ct = default)
    {
        var stored = await FindAsync(refreshToken, ct) ?? throw new UnauthorizedException(InvalidRefreshToken);
        var now = UtcNow();

        if (stored.IsRevoked)
        {
            // A rotated (or revoked) token came back: either the client replayed it or it was stolen. We cannot
            // tell which party is legitimate, so the whole family is revoked and both must sign in again.
            await RevokeFamilyAsync(stored.FamilyId, now, "Reuse detected", ct);
            await db.SaveChangesAsync(ct);

            metrics.RefreshTokenReuseDetected();
            logger.LogWarning("Refresh token reuse detected for user {UserId}, family {FamilyId}; family revoked",
                stored.UserId, stored.FamilyId);
            throw new UnauthorizedException(InvalidRefreshToken);
        }

        if (stored.ExpiresAtUtc <= now)
        {
            throw new UnauthorizedException(InvalidRefreshToken);
        }

        var replacement = AddRefreshToken(stored.User, stored.FamilyId);
        stored.Revoke(now, "Rotated");
        stored.ReplacedBy = replacement.Entity; // audit chain; EF inserts the child before updating the parent

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // RevokedAtUtc is a concurrency token: a parallel request rotated the same token first. Treat this one as
            // a replay instead of minting a second valid child.
            throw new UnauthorizedException(InvalidRefreshToken);
        }

        return CreateResult(stored.User, replacement);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        var stored = await FindAsync(refreshToken, ct);
        if (stored is null)
        {
            return; // Idempotent: nothing to revoke.
        }

        await RevokeFamilyAsync(stored.FamilyId, UtcNow(), "Logout", ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<UserDto> GetCurrentUserAsync(CancellationToken ct = default)
    {
        return await db.Users
                   .Where(u => u.Id == currentUser.UserId)
                   .Select(u => new UserDto(u.Id, u.Email, u.DisplayName))
                   .FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException("User", currentUser.UserId);
    }

    internal static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private async Task<RefreshToken?> FindAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || refreshToken.Length > 256)
        {
            return null;
        }

        var hash = RefreshTokenCrypto.Hash(refreshToken);
        return await db.RefreshTokens.Include(t => t.User).FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTime now, string reason, CancellationToken ct)
    {
        var active = await db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(ct);

        foreach (var token in active)
        {
            token.Revoke(now, reason);
        }
    }

    private IssuedRefreshToken AddRefreshToken(User user, Guid familyId)
    {
        var now = UtcNow();
        var raw = RefreshTokenCrypto.Generate();
        var entity = new RefreshToken
        {
            User = user,
            FamilyId = familyId,
            TokenHash = RefreshTokenCrypto.Hash(raw),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(refreshOptions.Value.RefreshTokenDays)
        };
        db.RefreshTokens.Add(entity);
        return new IssuedRefreshToken(raw, entity);
    }

    private AuthResult CreateResult(User user, IssuedRefreshToken refresh)
    {
        var token = tokenGenerator.Generate(user);
        var response = new AuthResponse(token.Token, token.ExpiresAtUtc, new UserDto(user.Id, user.Email, user.DisplayName));
        return new AuthResult(response, refresh.RawToken, refresh.Entity.ExpiresAtUtc);
    }

    private DateTime UtcNow() => clock.GetUtcNow().UtcDateTime;

    private sealed record IssuedRefreshToken(string RawToken, RefreshToken Entity);
}
