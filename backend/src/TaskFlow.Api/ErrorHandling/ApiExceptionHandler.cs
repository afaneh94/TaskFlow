using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Application.Common.Exceptions;

namespace TaskFlow.Api.ErrorHandling;

/// <summary>
/// Maps exceptions to RFC 9457 ProblemDetails. Expected application errors become 4xx with their message; anything
/// else is a 500 whose details are only shown in Development. The response body is written by
/// <see cref="IProblemDetailsService"/>, so traceId/correlationId are added in one place (see ProblemDetailsSetup).
/// </summary>
public sealed class ApiExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = Map(httpContext, exception);
        var status = problem.Status ?? StatusCodes.Status500InternalServerError;

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogInformation("Request {Method} {Path} failed with {Status}: {Reason}",
                httpContext.Request.Method, httpContext.Request.Path, status, exception.Message);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }

    private ProblemDetails Map(HttpContext context, Exception exception) => exception switch
    {
        ValidationException validation => new ValidationProblemDetails(
            validation.Errors
                .GroupBy(e => ToCamelCase(e.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray()))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred."
        },
        NotFoundException => Create(StatusCodes.Status404NotFound, "Resource not found", exception.Message),
        ForbiddenException => Create(StatusCodes.Status403Forbidden, "Forbidden", exception.Message),
        ConflictException => Create(StatusCodes.Status409Conflict, "Conflict", exception.Message),
        // Optimistic concurrency: someone else saved the row after the client read it.
        DbUpdateConcurrencyException => Create(StatusCodes.Status409Conflict, "Concurrency conflict",
            "The resource was changed by someone else. Reload it and try again."),
        UnauthorizedException or UnauthorizedAccessException =>
            Create(StatusCodes.Status401Unauthorized, "Unauthorized", exception.Message),
        OperationCanceledException when context.RequestAborted.IsCancellationRequested =>
            Create(499, "Client closed request", null),
        _ => Create(
            StatusCodes.Status500InternalServerError,
            "An unexpected error occurred.",
            environment.IsDevelopment() ? exception.ToString() : null)
    };

    private static ProblemDetails Create(int status, string title, string? detail) =>
        new() { Status = status, Title = title, Detail = detail };

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
