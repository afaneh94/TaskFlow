using System.Net;
using FluentAssertions;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

public sealed class ProjectAndTaskTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    [Fact]
    public async Task Team_can_plan_and_work_a_board_end_to_end()
    {
        var owner = await RegisterAsync("Olivia");
        var dev = await RegisterAsync("Dev");

        var project = await owner.CreateProjectAsync("Launch");
        project.MyRole.Should().Be("Owner");
        await owner.AddMemberAsync(project, dev);

        var spec = await owner.CreateTaskAsync(project, "Write spec", assigneeId: dev.Id);
        var build = await owner.CreateTaskAsync(project, "Build it");
        spec.Position.Should().Be(0);
        build.Position.Should().Be(1);

        // The member moves the second task to the top of In progress.
        var moved = await dev.Client.PatchJsonAsync($"/api/v1/tasks/{build.Id}/move", new { status = "InProgress", position = 0 });
        moved.StatusCode.Should().Be(HttpStatusCode.OK);

        var comment = await dev.Client.PostJsonAsync($"/api/v1/tasks/{build.Id}/comments", new { body = "Starting now" });
        comment.StatusCode.Should().Be(HttpStatusCode.Created);

        var board = await owner.Client.GetAsync<List<TaskBody>>($"/api/v1/projects/{project.Id}/tasks");
        board.OrderBy(t => t.Title).Select(t => (t.Title, t.Status, t.Position)).Should().Equal(
            ("Build it", "InProgress", 0),
            ("Write spec", "Todo", 0));
        board.Single(t => t.Title == "Build it").CommentCount.Should().Be(1);

        var activity = await owner.Client.GetAsync<PageBody<ActivityBody>>($"/api/v1/projects/{project.Id}/activity?pageSize=10");
        activity.Items.Select(a => a.Type).Should().Equal("CommentAdded", "TaskMoved", "TaskCreated", "TaskCreated", "MemberAdded");
        activity.Items[1].ActorName.Should().Be("Dev");
        activity.Items[1].Summary.Should().Be("moved “Build it” from To do to In progress");

        var dashboard = await dev.Client.GetAsync<System.Text.Json.JsonElement>("/api/v1/dashboard");
        dashboard.GetProperty("totalTasks").GetInt32().Should().Be(2);
        dashboard.GetProperty("myTasks").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Created_task_location_header_uses_the_versioned_route()
    {
        var owner = await RegisterAsync("Olivia");
        var project = await owner.CreateProjectAsync();

        var response = await owner.Client.PostJsonAsync($"/api/v1/projects/{project.Id}/tasks",
            new { title = "Has a location", priority = "Low" });

        response.Headers.Location!.AbsolutePath.Should().MatchRegex(@"^/api/v1/tasks/\d+$");
        response.Headers.GetValues("api-supported-versions").Should().Contain("1.0");
    }

    [Fact]
    public async Task Concurrent_edit_with_a_stale_row_version_is_rejected_with_409()
    {
        var owner = await RegisterAsync("Olivia");
        var dev = await RegisterAsync("Dev");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, dev);
        var task = await owner.CreateTaskAsync(project, "Contended");

        // Both users opened the task with the same version; the owner saves first.
        var first = await owner.Client.PutJsonAsync($"/api/v1/tasks/{task.Id}",
            new { title = "Owner's title", priority = "Low", rowVersion = task.RowVersion });
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var saved = await first.ReadAsync<TaskBody>();
        saved.RowVersion.Should().NotBe(task.RowVersion, "SQL Server bumps rowversion on every write");

        var second = await dev.Client.PutJsonAsync($"/api/v1/tasks/{task.Id}",
            new { title = "Dev's title", priority = "High", rowVersion = task.RowVersion });

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await second.ReadProblemAsync()).GetProperty("detail").GetString().Should().Contain("changed by someone else");
        (await owner.Client.GetAsync<TaskBody>($"/api/v1/tasks/{task.Id}")).Title.Should().Be("Owner's title");
    }

    [Fact]
    public async Task Update_without_a_row_version_is_400()
    {
        var owner = await RegisterAsync("Olivia");
        var project = await owner.CreateProjectAsync();
        var task = await owner.CreateTaskAsync(project, "Versionless");

        var response = await owner.Client.PutJsonAsync($"/api/v1/tasks/{task.Id}", new { title = "x", priority = "Low" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.ReadProblemAsync()).GetProperty("errors").TryGetProperty("rowVersion", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Assignee_must_be_a_project_member()
    {
        var owner = await RegisterAsync("Olivia");
        var stranger = await RegisterAsync("Stranger");
        var project = await owner.CreateProjectAsync();

        var response = await owner.Client.PostJsonAsync($"/api/v1/projects/{project.Id}/tasks",
            new { title = "Nope", priority = "Low", assigneeId = stranger.Id });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Deleting_a_task_closes_the_gap_and_keeps_its_history()
    {
        var owner = await RegisterAsync("Olivia");
        var project = await owner.CreateProjectAsync();
        var a = await owner.CreateTaskAsync(project, "A");
        await owner.CreateTaskAsync(project, "B");

        (await owner.Client.DeleteAsync($"/api/v1/tasks/{a.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var board = await owner.Client.GetAsync<List<TaskBody>>($"/api/v1/projects/{project.Id}/tasks");
        board.Should().ContainSingle().Which.Position.Should().Be(0);
        var activity = await owner.Client.GetAsync<PageBody<ActivityBody>>($"/api/v1/projects/{project.Id}/activity");
        activity.Items[0].Should().Match<ActivityBody>(x => x.Type == "TaskDeleted" && x.TaskId == a.Id);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task Invalid_paging_parameters_are_400(string query)
    {
        var owner = await RegisterAsync("Olivia");
        var project = await owner.CreateProjectAsync();

        var response = await owner.Client.GetAsync($"/api/v1/projects/{project.Id}/activity?{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Activity_feed_pages_through_history()
    {
        var owner = await RegisterAsync("Olivia");
        var project = await owner.CreateProjectAsync();
        for (var i = 0; i < 5; i++)
        {
            await owner.CreateTaskAsync(project, $"Task {i}");
        }

        var page1 = await owner.Client.GetAsync<PageBody<ActivityBody>>($"/api/v1/projects/{project.Id}/activity?page=1&pageSize=2");
        var page3 = await owner.Client.GetAsync<PageBody<ActivityBody>>($"/api/v1/projects/{project.Id}/activity?page=3&pageSize=2");

        page1.TotalCount.Should().Be(5);
        page1.TotalPages.Should().Be(3);
        page1.Items.Select(a => a.Summary).Should().Equal(
            "created “Task 4” in To do", "created “Task 3” in To do");
        page3.Items.Should().ContainSingle();
        page3.HasNextPage.Should().BeFalse();
    }
}
