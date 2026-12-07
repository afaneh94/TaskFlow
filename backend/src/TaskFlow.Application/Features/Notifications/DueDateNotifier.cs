using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Common.Diagnostics;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Features.Activity;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Application.Features.Notifications;

/// <summary>
/// One pass of the due-date reminder job: notifies each assignee of open tasks that are due today or tomorrow
/// (<see cref="NotificationType.DueSoon"/>) or already past due (<see cref="NotificationType.Overdue"/>).
/// Due dates are calendar dates, so "due within 24 hours" is evaluated in UTC calendar days.
/// </summary>
public sealed class DueDateNotifier(
    IApplicationDbContext db,
    TimeProvider clock,
    INotificationPublisher publisher,
    TaskFlowMetrics metrics,
    ILogger<DueDateNotifier> logger)
{
    /// <summary>Upper bound per pass so one tick can't build an unbounded batch; the rest is picked up next tick.</summary>
    public const int BatchSize = 500;

    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var tomorrow = today.AddDays(1);

        var candidates = await db.Tasks
            .AsNoTracking()
            .Where(t => t.AssigneeId != null
                        && t.Status != TaskItemStatus.Done
                        && t.DueDate != null
                        && t.DueDate <= tomorrow)
            .Select(t => new Candidate(t.Id, t.ProjectId, t.Title, t.AssigneeId!.Value, t.DueDate!.Value))
            .ToListAsync(ct);

        if (candidates.Count == 0)
        {
            return 0;
        }

        var taskIds = candidates.Select(c => c.TaskId).ToList();
        var existing = (await db.Notifications
                .AsNoTracking()
                .Where(n => taskIds.Contains(n.TaskId))
                .Select(n => new { n.UserId, n.TaskId, n.Type, n.DueDate })
                .ToListAsync(ct))
            .Select(n => (n.UserId, n.TaskId, n.Type, n.DueDate))
            .ToHashSet();

        var created = candidates
            .Select(c => (Candidate: c, Type: c.DueDate < today ? NotificationType.Overdue : NotificationType.DueSoon))
            .Where(x => !existing.Contains((x.Candidate.AssigneeId, x.Candidate.TaskId, x.Type, x.Candidate.DueDate)))
            .Take(BatchSize)
            .Select(x => new Notification
            {
                UserId = x.Candidate.AssigneeId,
                TaskId = x.Candidate.TaskId,
                ProjectId = x.Candidate.ProjectId,
                Type = x.Type,
                DueDate = x.Candidate.DueDate,
                Message = Describe(x.Candidate, x.Type, today),
                CreatedAtUtc = now
            })
            .ToList();

        if (created.Count == 0)
        {
            return 0;
        }

        db.Notifications.AddRange(created);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Another instance inserted some of the same reminders between our read and write; the unique index
            // rejected the batch. Nothing is lost: the next tick re-reads and inserts whatever is still missing.
            logger.LogWarning(ex, "Reminder batch conflicted with a concurrent run; will retry next tick");
            return 0;
        }

        metrics.NotificationsCreated(created.Count);
        foreach (var n in created)
        {
            await publisher.NotificationCreatedAsync(n.UserId, NotificationService.ToDto(n), ct);
        }

        logger.LogInformation("Created {Count} due-date notifications", created.Count);
        return created.Count;
    }

    private static string Describe(Candidate c, NotificationType type, DateOnly today)
    {
        var title = ActivityText.Quote(c.Title);
        if (type == NotificationType.Overdue)
        {
            return $"{title} is overdue (was due {c.DueDate.ToString("MMM d", CultureInfo.InvariantCulture)})";
        }

        return c.DueDate == today ? $"{title} is due today" : $"{title} is due tomorrow";
    }

    private sealed record Candidate(int TaskId, int ProjectId, string Title, int AssigneeId, DateOnly DueDate);
}
