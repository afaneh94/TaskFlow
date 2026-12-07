using System.Diagnostics;
using Serilog.Context;

namespace TaskFlow.Api.Middleware;

/// <summary>
/// Accepts an inbound <c>X-Correlation-ID</c> (or generates one), echoes it on the response and pushes it into the
/// logging scope and the current trace, so a single request can be followed across logs, traces and client reports.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-ID";
    public const string ItemKey = "CorrelationId";
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ReadValidHeader(context.Request.Headers[HeaderName]) ?? Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = correlationId;
        Activity.Current?.SetTag("correlation.id", correlationId);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(ItemKey, correlationId))
        {
            await next(context);
        }
    }

    public static string? Get(HttpContext context) => context.Items[ItemKey] as string;

    /// <summary>Only trusts short, header-safe values so callers can't inject arbitrary data into logs.</summary>
    private static string? ReadValidHeader(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Length <= MaxLength
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? value
            : null;
}
