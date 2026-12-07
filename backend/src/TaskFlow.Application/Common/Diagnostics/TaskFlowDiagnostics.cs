namespace TaskFlow.Application.Common.Diagnostics;

/// <summary>Names of the application's own ActivitySource and Meter, registered with OpenTelemetry by the API.</summary>
public static class TaskFlowDiagnostics
{
    public const string ServiceName = "TaskFlow.Api";
    public const string ActivitySourceName = "TaskFlow";
    public const string MeterName = "TaskFlow";
}
