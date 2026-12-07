using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

public sealed class RealtimeTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private HubConnection Connect(string? accessToken) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(Factory.Server.BaseAddress, "hubs/board"), options =>
            {
                // TestServer has no real sockets; long polling goes through its in-memory handler.
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Factory.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult(accessToken);
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions = HttpExtensions.Json)
            .Build();

    [Fact]
    public async Task Members_watching_a_board_receive_changes_made_by_others()
    {
        var owner = await RegisterAsync("Owner");
        var watcher = await RegisterAsync("Watcher");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, watcher);

        await using var connection = Connect(watcher.AccessToken);
        var created = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var moved = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("TaskCreated", e => created.TrySetResult(e));
        connection.On<JsonElement>("TaskMoved", e => moved.TrySetResult(e));
        await connection.StartAsync();
        await connection.InvokeAsync("JoinProject", project.Id);

        var task = await owner.CreateTaskAsync(project, "Live!");
        await owner.Client.PatchJsonAsync($"/api/v1/tasks/{task.Id}/move", new { status = "Review", position = 0 });

        var createdEvent = await created.Task.WaitAsync(Timeout);
        createdEvent.GetProperty("projectId").GetInt32().Should().Be(project.Id);
        createdEvent.GetProperty("actorId").GetInt32().Should().Be(owner.Id);
        createdEvent.GetProperty("task").GetProperty("title").GetString().Should().Be("Live!");

        var movedEvent = await moved.Task.WaitAsync(Timeout);
        movedEvent.GetProperty("task").GetProperty("status").GetString().Should().Be("Review");
    }

    [Fact]
    public async Task Non_members_cannot_join_a_project_group()
    {
        var owner = await RegisterAsync("Owner");
        var outsider = await RegisterAsync("Outsider");
        var project = await owner.CreateProjectAsync();

        await using var connection = Connect(outsider.AccessToken);
        await connection.StartAsync();

        var join = () => connection.InvokeAsync("JoinProject", project.Id);

        (await join.Should().ThrowAsync<HubException>()).Which.Message.Should().Contain("Project not found");
    }

    [Fact]
    public async Task Hub_rejects_anonymous_connections()
    {
        await using var connection = Connect(accessToken: null);

        var start = () => connection.StartAsync();

        (await start.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Negotiate_accepts_the_token_from_the_query_string_only_on_hub_paths()
    {
        var user = await RegisterAsync("Ada");
        var client = NewClient();

        var negotiate = await client.PostAsync($"/hubs/board/negotiate?negotiateVersion=1&access_token={user.AccessToken}", null);
        var api = await client.GetAsync($"/api/v1/auth/me?access_token={user.AccessToken}");

        negotiate.StatusCode.Should().Be(HttpStatusCode.OK);
        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "REST endpoints only accept the Authorization header");
    }

    [Fact]
    public async Task Reminder_notifications_are_pushed_to_the_recipient()
    {
        var owner = await RegisterAsync("Owner");
        var project = await owner.CreateProjectAsync();
        await owner.CreateTaskAsync(project, "Due", assigneeId: owner.Id, dueDate: DateOnly.FromDateTime(DateTime.UtcNow));

        await using var connection = Connect(owner.AccessToken);
        var pushed = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>("NotificationCreated", e => pushed.TrySetResult(e));
        await connection.StartAsync();

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Application.Features.Notifications.DueDateNotifier>().RunAsync();
        }

        (await pushed.Task.WaitAsync(Timeout)).GetProperty("message").GetString().Should().Contain("is due today");
    }
}
