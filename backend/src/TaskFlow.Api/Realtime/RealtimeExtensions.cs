using Microsoft.AspNetCore.SignalR;
using TaskFlow.Application.Features.Notifications;
using TaskFlow.Application.Features.Realtime;

namespace TaskFlow.Api.Realtime;

public static class RealtimeExtensions
{
    public static IServiceCollection AddRealtime(this IServiceCollection services)
    {
        services.AddSignalR(options => options.EnableDetailedErrors = false);
        services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
        services.AddSingleton<IBoardEventPublisher, SignalRBoardEventPublisher>();
        services.AddSingleton<INotificationPublisher, SignalRNotificationPublisher>();
        return services;
    }
}
