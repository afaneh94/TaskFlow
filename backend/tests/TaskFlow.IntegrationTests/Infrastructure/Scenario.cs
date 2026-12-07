using FluentAssertions;

namespace TaskFlow.IntegrationTests.Infrastructure;

/// <summary>Small HTTP-level builders so tests read as user journeys rather than plumbing.</summary>
public static class Scenario
{
    public static async Task<ProjectBody> CreateProjectAsync(this TestUser owner, string name = "Apollo")
    {
        var response = await owner.Client.PostJsonAsync("/api/v1/projects", new { name, description = "IT project" });
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        return await response.ReadAsync<ProjectBody>();
    }

    public static async Task AddMemberAsync(this TestUser owner, ProjectBody project, TestUser member)
    {
        var response = await owner.Client.PostJsonAsync($"/api/v1/projects/{project.Id}/members", new { email = member.Email });
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
    }

    public static async Task<TaskBody> CreateTaskAsync(
        this TestUser user, ProjectBody project, string title, int? assigneeId = null, DateOnly? dueDate = null)
    {
        var response = await user.Client.PostJsonAsync($"/api/v1/projects/{project.Id}/tasks",
            new { title, description = (string?)null, priority = "High", dueDate, assigneeId });
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        return await response.ReadAsync<TaskBody>();
    }
}
