using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using TaskFlow.Application.Features.Notifications;
using TaskFlow.Application.Features.Realtime;

namespace TaskFlow.Api.Realtime;

public static class RealtimeExtensions
{
    public static IServiceCollection AddRealtime(this IServiceCollection services)
    {
        services.AddSignalR(options => options.EnableDetailedErrors = false)
            // Same wire format as the REST API: enums as strings ("InProgress", not 1).
            .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
        services.AddSingleton<IBoardEventPublisher, SignalRBoardEventPublisher>();
        services.AddSingleton<INotificationPublisher, SignalRNotificationPublisher>();
        return services;
    }
}
