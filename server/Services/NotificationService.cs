using Microsoft.AspNetCore.SignalR;
using ProjectG.DTOs;
using ProjectG.Hubs;

namespace ProjectG.Services;

public interface INotificationService
{
    // повідомлення про новий запит у друзі
    Task FriendRequestReceivedAsync(string recipientId, FriendRequestDto request);

    // повідомлення про нове повідомлення в чаті
    Task MessageReceivedAsync(IReadOnlyList<string> recipientIds, ChatMessageDto message);

    //актиульний стан кімнати гравцю
    Task RoomUpdatedAsync(string userId, RoomStateDto state);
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

    public async Task MessageReceivedAsync(IReadOnlyList<string> recipientIds, ChatMessageDto message)
    {
        if (recipientIds.Count == 0) { return; }

        try
        {
            await hub.Clients.Users(recipientIds)
                .SendAsync(NotificationEvents.MessageReceived, message);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Не вдалося надіслати MessageReceived (чат {ChatId})", message.ChatId);
        }
    }

    public async Task RoomUpdatedAsync(string userId, RoomStateDto state)
    {
        try
        {
            await hub.Clients.User(userId)
                .SendAsync(NotificationEvents.RoomUpdated, state);
        }
        catch (Exception ex)
        {
            //стан для обнови сторінки
            logger.LogWarning(ex, "Не вдалося надіслати RoomUpdated (кімната {RoomId})", state.Id);
        }
    }
}