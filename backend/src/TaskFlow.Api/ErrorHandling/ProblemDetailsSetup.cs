using System.Diagnostics;
using TaskFlow.Api.Middleware;

namespace TaskFlow.Api.ErrorHandling;

public static class ProblemDetailsSetup
{
    /// <summary>
    /// Every error response - thrown exceptions, framework 401/404/405s and rate-limit rejections - goes through the
    /// ProblemDetails service, so clients always get the same shape including <c>traceId</c> (W3C trace id, matches
    /// the OpenTelemetry trace) and <c>correlationId</c>.
    /// </summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var http = context.HttpContext;
            context.ProblemDetails.Instance ??= http.Request.Path;
            context.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? http.TraceIdentifier;

            if (CorrelationIdMiddleware.Get(http) is { } correlationId)
            {
                context.ProblemDetails.Extensions["correlationId"] = correlationId;
            }
        });
        services.AddExceptionHandler<ApiExceptionHandler>();
        return services;
    }
}
