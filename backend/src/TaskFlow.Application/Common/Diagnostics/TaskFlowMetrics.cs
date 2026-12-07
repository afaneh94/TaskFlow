using System.Diagnostics.Metrics;

namespace TaskFlow.Application.Common.Diagnostics;

/// <summary>Business and security counters exported through OpenTelemetry (meter <c>TaskFlow</c>).</summary>
public sealed class TaskFlowMetrics
{
    private readonly Counter<long> _refreshTokenReuse;
    private readonly Counter<long> _notificationsCreated;

    public TaskFlowMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        var meter = meterFactory.Create(TaskFlowDiagnostics.MeterName);

        _refreshTokenReuse = meter.CreateCounter<long>(
            "taskflow.auth.refresh_token_reuse",
            description: "Rotated refresh tokens presented again; each one revokes a token family. Alert on spikes.");

        _notificationsCreated = meter.CreateCounter<long>(
            "taskflow.notifications.created",
            description: "Due-date reminders created by the background job.");
    }

    public void RefreshTokenReuseDetected() => _refreshTokenReuse.Add(1);

    public void NotificationsCreated(int count) => _notificationsCreated.Add(count);
}
