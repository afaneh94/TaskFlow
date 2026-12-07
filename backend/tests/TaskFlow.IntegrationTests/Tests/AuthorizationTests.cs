using System.Net;
using FluentAssertions;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

/// <summary>
/// The access rules, end to end: non-members get 404 (a project's existence isn't revealed), members lacking the
/// owner role get 403, anonymous callers get 401.
/// </summary>
public sealed class AuthorizationTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Anonymous_requests_to_protected_endpoints_are_401()
    {
        var client = NewClient();

        foreach (var url in new[] { "/api/v1/projects", "/api/v1/dashboard", "/api/v1/notifications", "/api/v1/tasks/1" })
        {
            (await client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }
    }

    [Fact]
    public async Task Non_members_get_404_for_everything_inside_a_project()
    {
        var owner = await RegisterAsync("Owner");
        var outsider = await RegisterAsync("Outsider");
        var project = await owner.CreateProjectAsync();
        var task = await owner.CreateTaskAsync(project, "Secret");

        var probes = new Func<HttpClient, Task<HttpResponseMessage>>[]
        {
            c => c.GetAsync($"/api/v1/projects/{project.Id}"),
            c => c.GetAsync($"/api/v1/projects/{project.Id}/tasks"),
            c => c.GetAsync($"/api/v1/projects/{project.Id}/activity"),
            c => c.GetAsync($"/api/v1/tasks/{task.Id}"),
            c => c.GetAsync($"/api/v1/tasks/{task.Id}/comments"),
            c => c.PatchJsonAsync($"/api/v1/tasks/{task.Id}/move", new { status = "Done", position = 0 }),
            c => c.DeleteAsync($"/api/v1/tasks/{task.Id}"),
            c => c.PostJsonAsync($"/api/v1/projects/{project.Id}/tasks", new { title = "Sneaky", priority = "Low" })
        };

        foreach (var probe in probes)
        {
            var response = await probe(outsider.Client);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, response.RequestMessage!.RequestUri!.ToString());
        }

        // And nothing changed.
        var board = await owner.Client.GetAsync<List<TaskBody>>($"/api/v1/projects/{project.Id}/tasks");
        board.Should().ContainSingle().Which.Status.Should().Be("Todo");
    }

    [Fact]
    public async Task Members_get_403_for_owner_only_actions()
    {
        var owner = await RegisterAsync("Owner");
        var member = await RegisterAsync("Member");
        var third = await RegisterAsync("Third");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, member);

        var update = await member.Client.PutJsonAsync($"/api/v1/projects/{project.Id}", new { name = "Renamed" });
        var invite = await member.Client.PostJsonAsync($"/api/v1/projects/{project.Id}/members", new { email = third.Email });
        var remove = await member.Client.DeleteAsync($"/api/v1/projects/{project.Id}/members/{owner.Id}");
        var delete = await member.Client.DeleteAsync($"/api/v1/projects/{project.Id}");

        new[] { update, invite, remove, delete }.Select(r => r.StatusCode)
            .Should().AllBeEquivalentTo(HttpStatusCode.Forbidden);
        (await delete.ReadProblemAsync()).GetProperty("title").GetString().Should().Be("Forbidden");
    }

    [Fact]
    public async Task Only_the_author_or_the_owner_can_delete_a_comment()
    {
        var owner = await RegisterAsync("Owner");
        var author = await RegisterAsync("Author");
        var other = await RegisterAsync("Other");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, author);
        await owner.AddMemberAsync(project, other);
        var task = await owner.CreateTaskAsync(project, "Discuss");

        var first = await (await author.Client.PostJsonAsync($"/api/v1/tasks/{task.Id}/comments", new { body = "one" })).ReadAsync<CommentBody>();
        var second = await (await author.Client.PostJsonAsync($"/api/v1/tasks/{task.Id}/comments", new { body = "two" })).ReadAsync<CommentBody>();

        (await other.Client.DeleteAsync($"/api/v1/comments/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await author.Client.DeleteAsync($"/api/v1/comments/{first.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await owner.Client.DeleteAsync($"/api/v1/comments/{second.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Removed_members_lose_access_and_their_tasks_are_unassigned()
    {
        var owner = await RegisterAsync("Owner");
        var member = await RegisterAsync("Member");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, member);
        var task = await owner.CreateTaskAsync(project, "Theirs", assigneeId: member.Id);

        (await owner.Client.DeleteAsync($"/api/v1/projects/{project.Id}/members/{member.Id}"))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await member.Client.GetAsync($"/api/v1/projects/{project.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await owner.Client.GetAsync<TaskBody>($"/api/v1/tasks/{task.Id}")).AssigneeId.Should().BeNull();
    }
}
