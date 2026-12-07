using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;

namespace TaskFlow.Infrastructure.Persistence.Seed;

/// <summary>Applies pending migrations and inserts demo data into an empty database (Development only).</summary>
public sealed class DbSeeder(AppDbContext db, IPasswordHasher passwordHasher, TimeProvider clock, ILogger<DbSeeder> logger)
{
    public const string DemoPassword = "Demo123!";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (db.Database.IsRelational())
        {
            await db.Database.MigrateAsync(ct);
        }

        if (await db.Users.AnyAsync(ct))
        {
            logger.LogInformation("Database already contains data; skipping seed.");
            return;
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var hash = passwordHasher.Hash(DemoPassword);

        var demo = new User { Email = "demo@taskflow.dev", DisplayName = "Demo User", PasswordHash = hash };
        var alex = new User { Email = "alex@taskflow.dev", DisplayName = "Alex Morgan", PasswordHash = hash };
        var sam = new User { Email = "sam@taskflow.dev", DisplayName = "Sam Rivera", PasswordHash = hash };
        db.Users.AddRange(demo, alex, sam);
        await db.SaveChangesAsync(ct);

        var website = new Project
        {
            Name = "Website Redesign",
            Description = "Refresh the marketing site with the new design system and improve Core Web Vitals."
        };
        website.AddMember(demo.Id, ProjectRole.Owner);
        website.AddMember(alex.Id, ProjectRole.Member);
        website.AddMember(sam.Id, ProjectRole.Member);

        var mobile = new Project
        {
            Name = "Mobile App Launch",
            Description = "Ship v1.0 of the companion mobile app to both app stores."
        };
        mobile.AddMember(alex.Id, ProjectRole.Owner);
        mobile.AddMember(demo.Id, ProjectRole.Member);

        db.Projects.AddRange(website, mobile);
        await db.SaveChangesAsync(ct);

        var tasks = new List<TaskItem>();

        void Add(Project project, string title, TaskItemStatus status, TaskPriority priority, User createdBy,
            User? assignee = null, int? dueInDays = null, string? description = null)
        {
            tasks.Add(new TaskItem
            {
                ProjectId = project.Id,
                Title = title,
                Description = description,
                Status = status,
                Priority = priority,
                CreatedById = createdBy.Id,
                AssigneeId = assignee?.Id,
                DueDate = dueInDays is { } d ? today.AddDays(d) : null,
                Position = tasks.Count(t => t.ProjectId == project.Id && t.Status == status)
            });
        }

        Add(website, "Audit current page performance", TaskItemStatus.Done, TaskPriority.High, demo, alex, -10,
            "Run Lighthouse on the top 10 pages and record the baseline scores.");
        Add(website, "Define colour and typography tokens", TaskItemStatus.Done, TaskPriority.Medium, demo, sam, -6);
        Add(website, "Build responsive navigation", TaskItemStatus.Review, TaskPriority.High, demo, alex, 2);
        Add(website, "Migrate blog to new layout", TaskItemStatus.InProgress, TaskPriority.Medium, alex, demo, -1,
            "Blog templates need the new card component and pagination.");
        Add(website, "Optimise hero images", TaskItemStatus.InProgress, TaskPriority.Low, demo, sam, 5);
        Add(website, "Write accessibility checklist", TaskItemStatus.Todo, TaskPriority.Medium, sam, demo, -3);
        Add(website, "Set up visual regression tests", TaskItemStatus.Todo, TaskPriority.High, demo, null, 14);
        Add(website, "Update footer links", TaskItemStatus.Todo, TaskPriority.Low, alex);

        Add(mobile, "Finalise onboarding flow", TaskItemStatus.InProgress, TaskPriority.Critical, alex, demo, 3);
        Add(mobile, "Push notification service", TaskItemStatus.Todo, TaskPriority.High, alex, alex, 10);
        Add(mobile, "App store screenshots", TaskItemStatus.Todo, TaskPriority.Medium, demo, demo, 7);
        Add(mobile, "Crash reporting integration", TaskItemStatus.Done, TaskPriority.High, alex, alex, -4);

        db.Tasks.AddRange(tasks);
        await db.SaveChangesAsync(ct);

        var nav = tasks.Single(t => t.Title == "Build responsive navigation");
        var blog = tasks.Single(t => t.Title == "Migrate blog to new layout");
        db.Comments.AddRange(
            new Comment { TaskItemId = nav.Id, AuthorId = alex.Id, Body = "PR is up - mobile menu uses the new drawer component." },
            new Comment { TaskItemId = nav.Id, AuthorId = demo.Id, Body = "Looks good. Can we double-check keyboard focus order?" },
            new Comment { TaskItemId = blog.Id, AuthorId = demo.Id, Body = "Blocked on the card component, should be unblocked tomorrow." });
        await db.SaveChangesAsync(ct);

        // A short, back-dated history so the activity feed isn't empty on first run.
        var now = clock.GetUtcNow().UtcDateTime;
        var history = new List<ActivityLog>();
        for (var i = 0; i < tasks.Count; i++)
        {
            var task = tasks[i];
            var entry = ActivityLog.Create(task.ProjectId, task.CreatedById, ActivityType.TaskCreated,
                $"created “{task.Title}” in {ColumnName(task.Status)}", task.Id);
            entry.OccurredAtUtc = now.AddHours(-(tasks.Count - i) * 6);
            history.Add(entry);
        }
        history.Add(Entry(website.Id, alex, ActivityType.TaskMoved, $"moved “{nav.Title}” from In progress to Review", nav.Id, hoursAgo: 5));
        history.Add(Entry(website.Id, alex, ActivityType.CommentAdded, $"commented on “{nav.Title}”", nav.Id, hoursAgo: 5));
        history.Add(Entry(website.Id, demo, ActivityType.CommentAdded, $"commented on “{nav.Title}”", nav.Id, hoursAgo: 3));
        history.Add(Entry(website.Id, demo, ActivityType.CommentAdded, $"commented on “{blog.Title}”", blog.Id, hoursAgo: 1));
        db.ActivityLogs.AddRange(history);
        await db.SaveChangesAsync(ct);

        ActivityLog Entry(int projectId, User actor, ActivityType type, string summary, int taskId, int hoursAgo)
        {
            var entry = ActivityLog.Create(projectId, actor.Id, type, summary, taskId);
            entry.OccurredAtUtc = now.AddHours(-hoursAgo);
            return entry;
        }

        static string ColumnName(TaskItemStatus status) => status switch
        {
            TaskItemStatus.Todo => "To do",
            TaskItemStatus.InProgress => "In progress",
            _ => status.ToString()
        };

        logger.LogInformation("Seeded {Users} users, {Projects} projects and {Tasks} tasks.", 3, 2, tasks.Count);
    }
}
