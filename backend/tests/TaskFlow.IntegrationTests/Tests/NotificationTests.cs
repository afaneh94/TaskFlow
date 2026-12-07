using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Application.Features.Notifications;
using TaskFlow.Domain.Entities;
using TaskFlow.IntegrationTests.Infrastructure;

namespace TaskFlow.IntegrationTests.Tests;

public sealed class NotificationTests(TaskFlowApiFactory factory) : ApiTestBase(factory)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Runs one tick of the reminder job exactly as the hosted service does: a fresh scope per run.</summary>
    private async Task<int> RunReminderJobAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DueDateNotifier>().RunAsync();
    }

    [Fact]
    public async Task Reminder_job_notifies_the_assignee_who_can_read_and_dismiss_it()
    {
        var owner = await RegisterAsync("Owner");
        var dev = await RegisterAsync("Dev");
        var project = await owner.CreateProjectAsync();
        await owner.AddMemberAsync(project, dev);
        var dueToday = await owner.CreateTaskAsync(project, "Ship it", assigneeId: dev.Id, dueDate: Today);
        await owner.CreateTaskAsync(project, "Late", assigneeId: dev.Id, dueDate: Today.AddDays(-3));
        await owner.CreateTaskAsync(project, "Later", assigneeId: dev.Id, dueDate: Today.AddDays(10));

        (await RunReminderJobAsync()).Should().Be(2);
        (await RunReminderJobAsync()).Should().Be(0, "the job is idempotent");

        (await dev.Client.GetAsync<CountBody>("/api/v1/notifications/unread-count")).Count.Should().Be(2);
        (await owner.Client.GetAsync<CountBody>("/api/v1/notifications/unread-count")).Count.Should().Be(0);

        var page = await dev.Client.GetAsync<PageBody<NotificationBody>>("/api/v1/notifications");
        page.Items.Select(n => n.Type).Should().BeEquivalentTo(["DueSoon", "Overdue"]);
        var dueSoon = page.Items.Single(n => n.TaskId == dueToday.Id);
        dueSoon.Message.Should().Be("“Ship it” is due today");

        (await owner.Client.PostAsync($"/api/v1/notifications/{dueSoon.Id}/read", null))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "users can't touch each other's notifications");
        (await dev.Client.PostAsync($"/api/v1/notifications/{dueSoon.Id}/read", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var unread = await dev.Client.GetAsync<PageBody<NotificationBody>>("/api/v1/notifications?unreadOnly=true");
        unread.Items.Should().ContainSingle().Which.Type.Should().Be("Overdue");

        (await dev.Client.PostAsync("/api/v1/notifications/read-all", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await dev.Client.GetAsync<CountBody>("/api/v1/notifications/unread-count")).Count.Should().Be(0);
    }

    [Fact]
    public async Task Database_unique_index_backs_the_idempotency_guarantee()
    {
        var owner = await RegisterAsync("Owner");
        var project = await owner.CreateProjectAsync();
        var task = await owner.CreateTaskAsync(project, "Due", assigneeId: owner.Id, dueDate: Today);
        await RunReminderJobAsync();

        // Simulate a second replica that read before the first one wrote.
        var act = () => Factory.WithDbContextAsync(async db =>
        {
            db.Notifications.Add(new Notification
            {
                UserId = owner.Id, TaskId = task.Id, ProjectId = project.Id,
                Type = Domain.Enums.NotificationType.DueSoon, DueDate = Today,
                Message = "duplicate", CreatedAtUtc = DateTime.UtcNow
            });
            return await db.SaveChangesAsync();
        });

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Deleting_a_task_removes_its_notifications()
    {
        var owner = await RegisterAsync("Owner");
        var project = await owner.CreateProjectAsync();
        var task = await owner.CreateTaskAsync(project, "Due", assigneeId: owner.Id, dueDate: Today);
        await RunReminderJobAsync();

        await owner.Client.DeleteAsync($"/api/v1/tasks/{task.Id}");

        (await owner.Client.GetAsync<CountBody>("/api/v1/notifications/unread-count")).Count.Should().Be(0);
    }
}
