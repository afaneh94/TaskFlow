using System.Diagnostics.Metrics;

namespace TaskFlow.Application.Common.Diagnostics;

/// <summary>Business and security counters exported through OpenTelemetry (meter <c>TaskFlow</c>).</summary>
public sealed class TaskFlowMetrics
{
    private readonly Counter<long> _refreshTokenReuse;

    public TaskFlowMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        var meter = meterFactory.Create(TaskFlowDiagnostics.MeterName);

        _refreshTokenReuse = meter.CreateCounter<long>(
            "taskflow.auth.refresh_token_reuse",
            description: "Rotated refresh tokens presented again; each one revokes a token family. Alert on spikes.");
    }

    public void RefreshTokenReuseDetected() => _refreshTokenReuse.Add(1);
}
