using FluentAssertions;
using TaskFlow.Application.Common.Exceptions;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Domain.Enums;
using TaskFlow.UnitTests.Common;

namespace TaskFlow.UnitTests.Services;

public sealed class ProjectServiceTests : IDisposable
{
    private readonly TestFixture _fx = new();

    [Fact]
    public async Task Create_makes_the_current_user_the_owner()
    {
        var alice = await _fx.AddUserAsync("Alice");
        _fx.ActAs(alice);

        var project = await _fx.ProjectService().CreateAsync(new SaveProjectRequest("  Apollo ", "Moonshot"));

        project.Name.Should().Be("Apollo");
        project.MyRole.Should().Be(ProjectRole.Owner);
        project.Members.Should().ContainSingle(m => m.UserId == alice.Id && m.Role == ProjectRole.Owner);
    }

    [Fact]
    public async Task GetMyProjects_returns_only_projects_the_user_belongs_to()
    {
        var alice = await _fx.AddUserAsync("Alice");
        var bob = await _fx.AddUserAsync("Bob");
        await _fx.AddProjectAsync("Alice only", alice);
        await _fx.AddProjectAsync("Shared", bob, alice);
        await _fx.AddProjectAsync("Bob only", bob);
        _fx.ActAs(alice);

        var projects = await _fx.ProjectService().GetMyProjectsAsync();

        projects.Select(p => p.Name).Should().BeEquivalentTo("Alice only", "Shared");
        projects.Single(p => p.Name == "Shared").MyRole.Should().Be(ProjectRole.Member);
    }

    [Fact]
    public async Task GetById_for_non_member_throws_not_found_to_hide_existence()
    {
        var alice = await _fx.AddUserAsync("Alice");
        var mallory = await _fx.AddUserAsync("Mallory");
        var project = await _fx.AddProjectAsync("Secret", alice);
        _fx.ActAs(mallory);

        var act = () => _fx.ProjectService().GetByIdAsync(project.Id);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task AddMember_by_non_owner_member_throws_forbidden()
    {
        var alice = await _fx.AddUserAsync("Alice");
        var bob = await _fx.AddUserAsync("Bob");
        var carol = await _fx.AddUserAsync("Carol");
        var project = await _fx.AddProjectAsync("Team", alice, bob);
        _fx.ActAs(bob);

        var act = () => _fx.ProjectService().AddMemberAsync(project.Id, new AddMemberRequest(carol.Email));

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task AddMember_by_owner_adds_user_and_rejects_duplicates()
    {
        var alice = await _fx.AddUserAsync("Alice");
        var bob = await _fx.AddUserAsync("Bob");
        var project = await _fx.AddProjectAsync("Team", alice);
        _fx.ActAs(alice);
        var service = _fx.ProjectService();

        var member = await service.AddMemberAsync(project.Id, new AddMemberRequest(bob.Email.ToUpperInvariant()));
        var duplicate = () => service.AddMemberAsync(project.Id, new AddMemberRequest(bob.Email));
        var unknown = () => service.AddMemberAsync(project.Id, new AddMemberRequest("ghost@example.test"));

        member.UserId.Should().Be(bob.Id);
        member.Role.Should().Be(ProjectRole.Member);
        await duplicate.Should().ThrowAsync<ConflictException>();
        await unknown.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RemoveMember_unassigns_their_tasks_in_that_project()
    {
        var alice = await _fx.AddUserAsync("Alice");
        var bob = await _fx.AddUserAsync("Bob");
        var project = await _fx.AddProjectAsync("Team", alice, bob);
        var task = await _fx.AddTaskAsync(project, alice, "Bob's task", assignee: bob);
        _fx.ActAs(alice);

        await _fx.ProjectService().RemoveMemberAsync(project.Id, bob.Id);

        _fx.Db.ProjectMembers.Should().NotContain(m => m.ProjectId == project.Id && m.UserId == bob.Id);
        _fx.Db.Tasks.Single(t => t.Id == task.Id).AssigneeId.Should().BeNull();
    }

    public void Dispose() => _fx.Dispose();
}
