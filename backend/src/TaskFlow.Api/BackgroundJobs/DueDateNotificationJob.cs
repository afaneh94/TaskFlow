using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using TaskFlow.Application.Features.Notifications;

namespace TaskFlow.Api.BackgroundJobs;

public sealed class DueDateNotificationJobOptions
{
    public const string SectionName = "Jobs:DueDateNotifications";

    public bool Enabled { get; init; } = true;

    [Range(10, 86_400)] public int IntervalSeconds { get; init; } = 300;
}

/// <summary>
/// Runs <see cref="DueDateNotifier"/> on a fixed interval. Each tick gets its own DI scope (and therefore its own
/// DbContext, which is not thread-safe and must not live for the app's lifetime). A failing tick is logged and the
/// loop continues; correctness across restarts and multiple replicas comes from the notifier's unique index, not from
/// this loop, so no distributed lock is needed.
/// </summary>
public sealed class DueDateNotificationJob(
    IServiceScopeFactory scopeFactory,
    IOptions<DueDateNotificationJobOptions> options,
    ILogger<DueDateNotificationJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Due-date notification job is disabled");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.IntervalSeconds));
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DueDateNotifier>().RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down.
        }
#pragma warning disable CA1031 // A transient failure (e.g. database blip) must not kill the job for the process lifetime.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.LogError(ex, "Due-date notification run failed");
        }
    }
}

public static class BackgroundJobExtensions
{
    public static IServiceCollection AddBackgroundJobs(this IServiceCollection services)
    {
        services.AddOptions<DueDateNotificationJobOptions>()
            .BindConfiguration(DueDateNotificationJobOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHostedService<DueDateNotificationJob>();
        return services;
    }
}
