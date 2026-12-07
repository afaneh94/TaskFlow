using FluentAssertions;
using FluentValidation;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Infrastructure.Identity;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class AuthServiceTests : IDisposable
{
    private readonly TestFixture _fx = new();
    private readonly AuthService _sut;

    public AuthServiceTests() => _sut = _fx.AuthService(new BCryptPasswordHasher());

    [Fact]
    public async Task Register_stores_normalized_email_and_hashed_password()
    {
        var response = await _sut.RegisterAsync(new RegisterRequest("  Jane@Example.TEST ", "Jane", "Secret123"));

        var user = _fx.Db.Users.Single();
        user.Email.Should().Be("jane@example.test");
        user.PasswordHash.Should().NotBe("Secret123").And.StartWith("$2");
        response.Response.AccessToken.Should().NotBeNullOrWhiteSpace();
        response.Response.User.Email.Should().Be("jane@example.test");
    }

    [Fact]
    public async Task Register_with_existing_email_in_different_case_throws_conflict()
    {
        await _sut.RegisterAsync(new RegisterRequest("jane@example.test", "Jane", "Secret123"));

        var act = () => _sut.RegisterAsync(new RegisterRequest("JANE@example.test", "Other Jane", "Secret123"));

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Register_with_weak_password_throws_validation_exception()
    {
        var act = () => _sut.RegisterAsync(new RegisterRequest("jane@example.test", "Jane", "short"));

        await act.Should().ThrowAsync<ValidationException>();
        _fx.Db.Users.Should().BeEmpty();
    }

    [Fact]
    public async Task Login_with_valid_credentials_returns_token()
    {
        await _sut.RegisterAsync(new RegisterRequest("jane@example.test", "Jane", "Secret123"));

        var response = await _sut.LoginAsync(new LoginRequest("Jane@Example.test", "Secret123"));

        response.Response.User.DisplayName.Should().Be("Jane");
        response.Response.AccessToken.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("jane@example.test", "WrongPass1")]
    [InlineData("nobody@example.test", "Secret123")]
    public async Task Login_with_bad_credentials_throws_unauthorized(string email, string password)
    {
        await _sut.RegisterAsync(new RegisterRequest("jane@example.test", "Jane", "Secret123"));

        var act = () => _sut.LoginAsync(new LoginRequest(email, password));

        await act.Should().ThrowAsync<UnauthorizedException>().WithMessage("Invalid email or password.");
    }

    public void Dispose() => _fx.Dispose();
}
