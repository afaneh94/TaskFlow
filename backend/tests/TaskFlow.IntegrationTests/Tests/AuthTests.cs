using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

public sealed class AuthTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    private const string RefreshCookie = "taskflow_refresh";

    [Fact]
    public async Task Register_returns_tokens_and_sets_a_locked_down_refresh_cookie()
    {
        var client = NewClient();

        var response = await client.PostJsonAsync("/api/v1/auth/register",
            new { email = "Ada@IT.test", displayName = "Ada", password = "Passw0rd!" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location!.AbsolutePath.Should().Be("/api/v1/auth/me");
        var body = await response.ReadAsync<AuthBody>();
        body.AccessToken.Should().NotBeNullOrEmpty();
        body.User.Email.Should().Be("ada@it.test");

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(RefreshCookie, StringComparison.Ordinal));
        cookie.Should().ContainEquivalentOf("httponly").And.ContainEquivalentOf("secure")
            .And.ContainEquivalentOf("samesite=strict").And.ContainEquivalentOf("path=/api/v1/auth");
        (await response.Content.ReadAsStringAsync()).Should().NotContain("refresh", "the refresh token never appears in a body");

        var stored = await Factory.WithDbContextAsync(db => db.RefreshTokens.SingleAsync());
        cookie.Should().NotContain(stored.TokenHash, "only a hash is persisted");
    }

    [Fact]
    public async Task Me_requires_a_valid_bearer_token()
    {
        var anonymous = await NewClient().GetAsync("/api/v1/auth/me");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var problem = await anonymous.ReadProblemAsync();
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();

        var user = await RegisterAsync("Grace");
        var me = await user.Client.GetAsync<UserBody>("/api/v1/auth/me");
        me.Id.Should().Be(user.Id);
    }

    [Fact]
    public async Task Login_with_wrong_password_is_401_without_revealing_which_part_was_wrong()
    {
        var user = await RegisterAsync("Linus");

        var wrongPassword = await NewClient().PostJsonAsync("/api/v1/auth/login", new { email = user.Email, password = "Wrong1234" });
        var unknownUser = await NewClient().PostJsonAsync("/api/v1/auth/login", new { email = "nobody@it.test", password = "Wrong1234" });

        wrongPassword.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await wrongPassword.ReadProblemAsync()).GetProperty("detail").GetString()
            .Should().Be((await unknownUser.ReadProblemAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Invalid_registration_returns_validation_problem_details()
    {
        var response = await NewClient().PostJsonAsync("/api/v1/auth/register",
            new { email = "not-an-email", displayName = "", password = "short" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.ReadProblemAsync();
        var errors = problem.GetProperty("errors");
        errors.TryGetProperty("email", out _).Should().BeTrue();
        errors.TryGetProperty("password", out _).Should().BeTrue();
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Duplicate_email_returns_409()
    {
        var user = await RegisterAsync("Barbara");

        var response = await NewClient().PostJsonAsync("/api/v1/auth/register",
            new { email = user.Email.ToUpperInvariant(), displayName = "Other", password = "Passw0rd!" });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Refresh_rotates_the_cookie_and_issues_a_working_access_token()
    {
        var (client, _, originalCookie) = await RegisterWithCookieAsync("Edsger");

        var response = await client.PostAsync("/api/v1/auth/refresh", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.ReadAsync<AuthBody>();
        var rotatedCookie = ReadCookie(response);
        rotatedCookie.Should().NotBe(originalCookie);

        var fresh = NewClient();
        fresh.DefaultRequestHeaders.Authorization = new("Bearer", body.AccessToken);
        (await fresh.GetAsync("/api/v1/auth/me")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Replaying_a_rotated_refresh_token_revokes_the_whole_session()
    {
        var client = NewClient();
        var login = await client.PostJsonAsync("/api/v1/auth/register",
            new { email = "mallory@it.test", displayName = "Mallory", password = "Passw0rd!" });
        var stolen = ReadCookie(login);

        // The legitimate client rotates; the cookie container now holds the new token.
        (await client.PostAsync("/api/v1/auth/refresh", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // The attacker replays the old one.
        var replay = await PostWithCookieAsync("/api/v1/auth/refresh", stolen);
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // ...which also kills the legitimate client's current token.
        (await client.PostAsync("/api/v1/auth/refresh", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var reasons = await Factory.WithDbContextAsync(db => db.RefreshTokens.Select(t => t.RevokedReason).ToListAsync());
        reasons.Should().OnlyContain(r => r != null).And.Contain("Reuse detected");
    }

    [Fact]
    public async Task Logout_revokes_the_refresh_token_and_clears_the_cookie()
    {
        var (client, _, cookie) = await RegisterWithCookieAsync("Margaret");

        var logout = await client.PostAsync("/api/v1/auth/logout", null);

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        logout.Headers.GetValues("Set-Cookie").Should().Contain(c => c.StartsWith(RefreshCookie + "=;", StringComparison.Ordinal));
        (await PostWithCookieAsync("/api/v1/auth/refresh", cookie)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_without_a_cookie_is_401()
    {
        var response = await NewClient().PostAsync("/api/v1/auth/refresh", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Auth_endpoints_are_rate_limited_per_client()
    {
        using var limited = Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Auth:PermitLimit", "2"));
        var client = limited.CreateClient();
        var login = new { email = "nobody@it.test", password = "Whatever1" };

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await client.PostJsonAsync("/api/v1/auth/login", login)).StatusCode);
        }

        statuses.Should().Equal(HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests);
    }

    /// <summary>Registers on a cookie-handling client and also returns the raw refresh token it was given.</summary>
    private async Task<(HttpClient Client, string AccessToken, string RefreshToken)> RegisterWithCookieAsync(string name)
    {
        var client = NewClient();
        var response = await client.PostJsonAsync("/api/v1/auth/register",
            new { email = $"{name.ToLowerInvariant()}@it.test", displayName = name, password = "Passw0rd!" });
        response.EnsureSuccessStatusCode();
        return (client, (await response.ReadAsync<AuthBody>()).AccessToken, ReadCookie(response));
    }

    private static string ReadCookie(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(RefreshCookie, StringComparison.Ordinal));
        return header[(RefreshCookie.Length + 1)..header.IndexOf(';', StringComparison.Ordinal)];
    }

    private async Task<HttpResponseMessage> PostWithCookieAsync(string url, string refreshToken)
    {
        var client = Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", $"{RefreshCookie}={refreshToken}");
        return await client.SendAsync(request);
    }
}
