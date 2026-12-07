using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Application.Common.Paging;
using TaskFlow.Application.Features.Activity;

namespace TaskFlow.Api.Controllers;

[ApiController]
[Authorize]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/projects/{projectId:int}/activity")]
[Produces("application/json")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public sealed class ActivityController(IActivityService activity) : ControllerBase
{
    /// <summary>The project's audit trail, newest first (members only).</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ActivityDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<ActivityDto>>> Get(
        int projectId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PageRequest.DefaultPageSize,
        CancellationToken ct = default) =>
        Ok(await activity.GetForProjectAsync(projectId, new PageRequest(page, pageSize), ct));
}
