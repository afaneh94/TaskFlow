using System.Net;
using System.Text.Json;
using FluentAssertions;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

/// <summary>Cross-cutting behaviour: health probes, correlation ids, error shape, headers, versioning.</summary>
public sealed class PlatformTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Liveness_and_readiness_probes_report_healthy()
    {
        var client = NewClient();

        var live = await client.GetAsync("/health/live");
        var ready = await client.GetAsync<JsonElement>("/health/ready");

        live.StatusCode.Should().Be(HttpStatusCode.OK);
        ready.GetProperty("status").GetString().Should().Be("Healthy");
        ready.GetProperty("checks")[0].GetProperty("name").GetString().Should().Be("database");
    }

    [Fact]
    public async Task Correlation_id_is_echoed_or_generated()
    {
        var client = NewClient();

        using var withId = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        withId.Headers.Add("X-Correlation-ID", "req-42");
        var echoed = await client.SendAsync(withId);

        using var malicious = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        malicious.Headers.TryAddWithoutValidation("X-Correlation-ID", "<script>alert(1)</script>");
        var replaced = await client.SendAsync(malicious);

        var generated = await client.GetAsync("/health/live");

        echoed.Headers.GetValues("X-Correlation-ID").Single().Should().Be("req-42");
        replaced.Headers.GetValues("X-Correlation-ID").Single().Should().MatchRegex("^[0-9a-f]{32}$");
        generated.Headers.GetValues("X-Correlation-ID").Single().Should().MatchRegex("^[0-9a-f]{32}$");
    }

    [Fact]
    public async Task Errors_are_problem_details_with_trace_and_correlation_ids()
    {
        var user = await RegisterAsync("Ada");
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/projects/999999");
        request.Headers.Add("X-Correlation-ID", "trace-me");

        var response = await user.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var problem = await response.ReadProblemAsync();
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("traceId").GetString().Should().MatchRegex("^[0-9a-f]{32}$");
        problem.GetProperty("correlationId").GetString().Should().Be("trace-me");
        problem.GetProperty("instance").GetString().Should().Be("/api/v1/projects/999999");
    }

    [Fact]
    public async Task Unmatched_routes_also_return_problem_details()
    {
        var response = await NewClient().GetAsync("/api/v1/does-not-exist");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.ReadProblemAsync()).GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Unversioned_and_unknown_versions_are_not_served()
    {
        var user = await RegisterAsync("Ada");

        (await user.Client.GetAsync("/api/projects")).IsSuccessStatusCode.Should().BeFalse();
        (await user.Client.GetAsync("/api/v2/projects")).IsSuccessStatusCode.Should().BeFalse();
        (await user.Client.GetAsync("/api/v1/projects")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await NewClient().GetAsync("/health/live");

        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("default-src 'none'");
        response.Headers.Contains("Server").Should().BeFalse();
    }
}
