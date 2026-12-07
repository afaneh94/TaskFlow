using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using TaskFlow.Application.Common.Diagnostics;

namespace TaskFlow.Api.Extensions;

public static class TelemetryExtensions
{
    /// <summary>
    /// OpenTelemetry traces and metrics for ASP.NET Core, HttpClient, EF Core and the runtime. Instrumentation is
    /// always on (it is cheap and feeds Activity.Current / trace ids into logs); the OTLP exporter is only added when
    /// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is configured, so local runs and tests need no collector.
    /// </summary>
    public static WebApplicationBuilder AddTelemetry(this WebApplicationBuilder builder)
    {
        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(
                    serviceName: TaskFlowDiagnostics.ServiceName,
                    serviceVersion: typeof(TelemetryExtensions).Assembly.GetName().Version?.ToString())
                .AddAttributes([new("deployment.environment", builder.Environment.EnvironmentName)]))
            .WithTracing(tracing => tracing
                .AddSource(TaskFlowDiagnostics.ActivitySourceName)
                .AddAspNetCoreInstrumentation(options =>
                {
                    // Probes are high-volume and uninteresting.
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health");
                    options.RecordException = true;
                })
                .AddHttpClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation())
            .WithMetrics(metrics => metrics
                .AddMeter(TaskFlowDiagnostics.MeterName)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            // Endpoint, protocol and headers are read from the standard OTEL_EXPORTER_OTLP_* variables.
            otel.UseOtlpExporter();
        }

        return builder;
    }
}
