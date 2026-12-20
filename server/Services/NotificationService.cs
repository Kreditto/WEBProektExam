using Microsoft.AspNetCore.SignalR;
using ProjectG.DTOs;
using ProjectG.Hubs;

namespace ProjectG.Services;

public interface INotificationService
{
    // povidomlenya pro zayavku v druzya v realnomu chasi
    Task FriendRequestReceivedAsync(string recipientId, FriendRequestDto request);
}

public class NotificationService(
    IHubContext<NotificationsHub> hub,
    ILogger<NotificationService> logger) : INotificationService
{
    public async Task FriendRequestReceivedAsync(string recipientId, FriendRequestDto request)
    {
        try
        {
            await hub.Clients.User(recipientId)
                .SendAsync(NotificationEvents.FriendRequestReceived, request);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Не вдалося надіслати FriendRequestReceived користувачу {UserId}", recipientId);
        }
    }
}