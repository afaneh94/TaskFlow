using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Application.Features.Comments;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class CommentsController(ICommentService comments) : ControllerBase
{
    [HttpGet("tasks/{taskId:int}/comments")]
    [ProducesResponseType<IReadOnlyList<CommentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CommentDto>>> GetForTask(int taskId, CancellationToken ct) =>
        Ok(await comments.GetForTaskAsync(taskId, ct));

    [HttpPost("tasks/{taskId:int}/comments")]
    [ProducesResponseType<CommentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CommentDto>> Add(int taskId, CreateCommentRequest request, CancellationToken ct)
    {
        var comment = await comments.AddAsync(taskId, request, ct);
        return CreatedAtAction(nameof(GetForTask), new { taskId }, comment);
    }

    /// <summary>Deletes a comment (author or project owner only).</summary>
    [HttpDelete("comments/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await comments.DeleteAsync(id, ct);
        return NoContent();
    }
}
