using System.IdentityModel.Tokens.Jwt;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace TaskFlow.Api.Extensions;

public static class LoggingExtensions
{
    /// <summary>
    /// Serilog: human-readable console output in Development, compact JSON (one event per line) everywhere else so
    /// log shippers can index properties such as CorrelationId, TraceId and UserId without parsing text.
    /// Levels and overrides come from the "Serilog" configuration section.
    /// </summary>
    public static WebApplicationBuilder AddSerilogLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) =>
        {
            var environment = services.GetRequiredService<IHostEnvironment>();

            logger
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", environment.ApplicationName)
                .Enrich.WithProperty("Environment", environment.EnvironmentName);

            if (environment.IsDevelopment())
            {
                logger.WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj} {CorrelationId}{NewLine}{Exception}",
                    formatProvider: System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());
            }
        });

        return builder;
    }

    /// <summary>One structured summary event per request instead of the framework's chatty per-stage logs.</summary>
    public static IApplicationBuilder UseStructuredRequestLogging(this IApplicationBuilder app) =>
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms";
            options.GetLevel = (context, _, exception) =>
                exception is not null || context.Response.StatusCode >= 500 ? LogEventLevel.Error
                : context.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
                : LogEventLevel.Information;
            // CorrelationId is already on the log context (CorrelationIdMiddleware runs first).
            options.EnrichDiagnosticContext = (diagnostics, context) =>
            {
                if (context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value is { } userId)
                {
                    diagnostics.Set("UserId", userId);
                }

                if (context.Connection.RemoteIpAddress is { } ip)
                {
                    diagnostics.Set("ClientIp", ip.ToString());
                }

                // RequestPath excludes the query string on purpose: it can carry secrets (the SignalR access_token).
                if (context.GetEndpoint()?.DisplayName is { } endpoint)
                {
                    diagnostics.Set("Endpoint", endpoint);
                }
            };
        });
}
