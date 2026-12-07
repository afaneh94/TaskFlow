using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TaskFlow.Application.Common.Diagnostics;
using TaskFlow.Application.Common.Interfaces;
using TaskFlow.Application.Common.Security;
using TaskFlow.Application.Features.Activity;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Comments;
using TaskFlow.Application.Features.Dashboard;
using TaskFlow.Application.Features.Notifications;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Realtime;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Entities;
using TaskFlow.Domain.Enums;
using TaskFlow.Infrastructure.Persistence;

namespace TaskFlow.UnitTests.Common;

/// <summary>
/// Builds application services on top of an isolated EF Core InMemory database.
/// Switch the acting user with <see cref="ActAs"/>.
/// </summary>
public sealed class TestFixture : IDisposable
{
    public static readonly DateOnly Today = new(2025, 6, 15);

    private readonly FakeCurrentUser _currentUser = new();

    public TestFixture()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"taskflow-tests-{Guid.NewGuid()}")
            .Options;
        Db = new AppDbContext(options);
        Clock = new FixedTimeProvider(new DateTimeOffset(Today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
    }

    public AppDbContext Db { get; }
    public FixedTimeProvider Clock { get; }
    public int CurrentUserId => _currentUser.UserId;

    public void ActAs(User user) => _currentUser.Id = user.Id;

    private ProjectAccessGuard Access => new(Db, _currentUser);

    public TaskFlowMetrics Metrics { get; } = new(new TestMeterFactory());

    /// <summary>Captures published board events so tests can assert on real-time behaviour.</summary>
    public RecordingBoardEventPublisher Events { get; } = new();

    public AuthService AuthService(IPasswordHasher hasher) => new(
        Db, hasher, new FakeTokenGenerator(), _currentUser,
        new RegisterRequestValidator(), new LoginRequestValidator(),
        Options.Create(new RefreshTokenOptions { RefreshTokenDays = 7 }), Clock, Metrics, NullLogger<AuthService>.Instance);

    public ProjectService ProjectService() => new(
        Db, _currentUser, Access, new SaveProjectRequestValidator(), new AddMemberRequestValidator());

    public TaskService TaskService() => new(
        Db, _currentUser, Access, Clock, new SaveTaskRequestValidator(), new MoveTaskRequestValidator(), Events);

    public CommentService CommentService() => new(Db, _currentUser, Access, new CreateCommentRequestValidator(), Events);

    public DashboardService DashboardService() => new(Db, _currentUser, Clock);

    public ActivityService ActivityService() => new(Db, Access);

    public List<(int UserId, NotificationDto Notification)> PushedNotifications { get; } = [];

    public DueDateNotifier DueDateNotifier() => new(
        Db, Clock, new RecordingNotificationPublisher(PushedNotifications), Metrics, NullLogger<DueDateNotifier>.Instance);

    public NotificationService NotificationService() => new(Db, _currentUser, Clock);

    public async Task<User> AddUserAsync(string name)
    {
        var user = new User
        {
            Email = $"{name.ToLowerInvariant()}@example.test",
            DisplayName = name,
            PasswordHash = "not-a-real-hash"
        };
        Db.Users.Add(user);
        await Db.SaveChangesAsync();
        return user;
    }

    public async Task<Project> AddProjectAsync(string name, User owner, params User[] members)
    {
        var project = new Project { Name = name };
        project.AddMember(owner.Id, ProjectRole.Owner);
        foreach (var member in members)
        {
            project.AddMember(member.Id, ProjectRole.Member);
        }

        Db.Projects.Add(project);
        await Db.SaveChangesAsync();
        return project;
    }

    public async Task<TaskItem> AddTaskAsync(Project project, User createdBy, string title,
        TaskItemStatus status = TaskItemStatus.Todo, int? position = null, User? assignee = null, DateOnly? due = null)
    {
        var task = new TaskItem
        {
            ProjectId = project.Id,
            Title = title,
            Status = status,
            Position = position ?? Db.Tasks.Count(t => t.ProjectId == project.Id && t.Status == status),
            CreatedById = createdBy.Id,
            AssigneeId = assignee?.Id,
            DueDate = due,
            // The InMemory provider does not generate rowversions; give each task a stable one.
            RowVersion = [0, 0, 0, 0, 0, 0, 0, 1]
        };
        Db.Tasks.Add(task);
        await Db.SaveChangesAsync();
        return task;
    }

    /// <summary>Reads the titles of a column in position order, bypassing the change tracker cache.</summary>
    public List<string> Column(Project project, TaskItemStatus status) =>
        Db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == project.Id && t.Status == status)
            .OrderBy(t => t.Position)
            .Select(t => t.Title)
            .ToList();

    public void Dispose() => Db.Dispose();

    private sealed class FakeCurrentUser : ICurrentUserService
    {
        public int Id { get; set; }
        public int UserId => Id > 0 ? Id : throw new UnauthorizedAccessException();
    }

    private sealed class FakeTokenGenerator : IJwtTokenGenerator
    {
        public AccessToken Generate(User user) => new($"token-for-{user.Id}", DateTime.UtcNow.AddHours(1));
    }
}

public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now = _now.Add(by);
}

/// <summary>Creates real (unlistened) meters so services that record metrics can be constructed in tests.</summary>
public sealed class TestMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(options);
        _meters.Add(meter);
        return meter;
    }

    public void Dispose() => _meters.ForEach(m => m.Dispose());
}


public sealed class RecordingBoardEventPublisher : IBoardEventPublisher
{
    public List<(string Name, int ProjectId, object Payload)> Published { get; } = [];

    public Task TaskCreatedAsync(TaskChangedEvent e, CancellationToken ct = default) => Record("TaskCreated", e.ProjectId, e);
    public Task TaskUpdatedAsync(TaskChangedEvent e, CancellationToken ct = default) => Record("TaskUpdated", e.ProjectId, e);
    public Task TaskMovedAsync(TaskChangedEvent e, CancellationToken ct = default) => Record("TaskMoved", e.ProjectId, e);
    public Task TaskDeletedAsync(TaskDeletedEvent e, CancellationToken ct = default) => Record("TaskDeleted", e.ProjectId, e);
    public Task CommentAddedAsync(CommentAddedEvent e, CancellationToken ct = default) => Record("CommentAdded", e.ProjectId, e);

    private Task Record(string name, int projectId, object payload)
    {
        Published.Add((name, projectId, payload));
        return Task.CompletedTask;
    }
}

public sealed class RecordingNotificationPublisher(List<(int UserId, NotificationDto Notification)> sink) : INotificationPublisher
{
    public Task NotificationCreatedAsync(int userId, NotificationDto notification, CancellationToken ct = default)
    {
        sink.Add((userId, notification));
        return Task.CompletedTask;
    }
}
