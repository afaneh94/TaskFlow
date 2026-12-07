using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Infrastructure.Identity;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class RefreshTokenTests : IDisposable
{
    private readonly TestFixture _fx = new();
    private readonly AuthService _sut;

    public RefreshTokenTests() => _sut = _fx.AuthService(new BCryptPasswordHasher());

    private Task<AuthResult> SignInAsync() =>
        _sut.RegisterAsync(new RegisterRequest("jane@example.test", "Jane", "Secret123"));

    [Fact]
    public async Task Sign_in_stores_only_a_hash_of_the_refresh_token()
    {
        var result = await SignInAsync();

        var stored = await _fx.Db.RefreshTokens.SingleAsync();
        stored.TokenHash.Should().Be(RefreshTokenCrypto.Hash(result.RefreshToken)).And.NotBe(result.RefreshToken);
        stored.ExpiresAtUtc.Should().Be(_fx.Clock.GetUtcNow().UtcDateTime.AddDays(7));
    }

    [Fact]
    public async Task Refresh_rotates_the_token_within_the_same_family()
    {
        var first = await SignInAsync();

        var second = await _sut.RefreshAsync(first.RefreshToken);

        second.RefreshToken.Should().NotBe(first.RefreshToken);
        second.Response.User.Email.Should().Be("jane@example.test");

        var tokens = await _fx.Db.RefreshTokens.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        tokens.Should().HaveCount(2);
        tokens.Select(t => t.FamilyId).Distinct().Should().ContainSingle();
        tokens[0].RevokedReason.Should().Be("Rotated");
        tokens[0].ReplacedByTokenId.Should().Be(tokens[1].Id);
        tokens[1].RevokedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_whole_family()
    {
        var first = await SignInAsync();
        var second = await _sut.RefreshAsync(first.RefreshToken);

        var replay = () => _sut.RefreshAsync(first.RefreshToken);
        await replay.Should().ThrowAsync<UnauthorizedException>();

        // The legitimate-looking newest token is now dead too: the attacker and the user both have to sign in again.
        var afterReuse = () => _sut.RefreshAsync(second.RefreshToken);
        await afterReuse.Should().ThrowAsync<UnauthorizedException>();

        (await _fx.Db.RefreshTokens.AsNoTracking().AllAsync(t => t.RevokedAtUtc != null)).Should().BeTrue();
        (await _fx.Db.RefreshTokens.AsNoTracking().CountAsync(t => t.RevokedReason == "Reuse detected")).Should().Be(1);
    }

    [Fact]
    public async Task Reuse_in_one_family_does_not_affect_other_sessions()
    {
        var laptop = await SignInAsync();
        var phone = await _sut.LoginAsync(new LoginRequest("jane@example.test", "Secret123"));
        await _sut.RefreshAsync(laptop.RefreshToken);

        await FluentActions.Invoking(() => _sut.RefreshAsync(laptop.RefreshToken)).Should().ThrowAsync<UnauthorizedException>();

        var phoneRefresh = await _sut.RefreshAsync(phone.RefreshToken);
        phoneRefresh.Response.AccessToken.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var result = await SignInAsync();
        _fx.Clock.Advance(TimeSpan.FromDays(7).Add(TimeSpan.FromSeconds(1)));

        var act = () => _sut.RefreshAsync(result.RefreshToken);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token-we-issued")]
    public async Task Unknown_or_missing_refresh_token_is_rejected(string? token)
    {
        await SignInAsync();

        var act = () => _sut.RefreshAsync(token);

        await act.Should().ThrowAsync<UnauthorizedException>();
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_is_idempotent()
    {
        var result = await SignInAsync();

        await _sut.LogoutAsync(result.RefreshToken);
        await _sut.LogoutAsync(result.RefreshToken);
        await _sut.LogoutAsync(null);

        var act = () => _sut.RefreshAsync(result.RefreshToken);
        await act.Should().ThrowAsync<UnauthorizedException>();
        (await _fx.Db.RefreshTokens.AsNoTracking().SingleAsync()).RevokedReason.Should().Be("Logout");
    }

    public void Dispose() => _fx.Dispose();
}
