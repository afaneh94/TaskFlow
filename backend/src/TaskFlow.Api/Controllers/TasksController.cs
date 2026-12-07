using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Application.Features.Tasks;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class TasksController(ITaskService tasks) : ControllerBase
{
    /// <summary>Returns all tasks of a project ordered by column and position (the Kanban board).</summary>
    [HttpGet("projects/{projectId:int}/tasks")]
    [ProducesResponseType<IReadOnlyList<TaskDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TaskDto>>> GetByProject(int projectId, CancellationToken ct) =>
        Ok(await tasks.GetByProjectAsync(projectId, ct));

    [HttpPost("projects/{projectId:int}/tasks")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskDto>> Create(int projectId, SaveTaskRequest request, CancellationToken ct)
    {
        var task = await tasks.CreateAsync(projectId, request, ct);
        return CreatedAtAction(nameof(GetById), new { id = task.Id }, task);
    }

    [HttpGet("tasks/{id:int}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TaskDto>> GetById(int id, CancellationToken ct) =>
        Ok(await tasks.GetByIdAsync(id, ct));

    [HttpPut("tasks/{id:int}")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskDto>> Update(int id, SaveTaskRequest request, CancellationToken ct) =>
        Ok(await tasks.UpdateAsync(id, request, ct));

    /// <summary>Moves a task to a column and zero-based position; sibling positions are renumbered.</summary>
    [HttpPatch("tasks/{id:int}/move")]
    [ProducesResponseType<TaskDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TaskDto>> Move(int id, MoveTaskRequest request, CancellationToken ct) =>
        Ok(await tasks.MoveAsync(id, request, ct));

    [HttpDelete("tasks/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await tasks.DeleteAsync(id, ct);
        return NoContent();
    }
}
