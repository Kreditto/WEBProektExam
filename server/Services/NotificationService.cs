using Microsoft.AspNetCore.SignalR;
using ProjectG.DTOs;
using ProjectG.Hubs;

namespace ProjectG.Services;

public interface INotificationService
{
    // povidomlenya pro zayavku v druzya v realnomu chasi
    Task FriendRequestReceivedAsync(string recipientId, FriendRequestDto request);
    // Надсилає нове повідомлення чату всім указаним користувачам, які зараз онлайн.
    Task MessageReceivedAsync(IReadOnlyList<string> recipientIds, ChatMessageDto message);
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
            // Заявку вже збережено в MongoDB
            logger.LogWarning(ex, "Не вдалося надіслати FriendRequestReceived користувачу {UserId}", recipientId);
        }
    }

    public async Task MessageReceivedAsync(IReadOnlyList<string> recipientIds, ChatMessageDto message)
    {
        if (recipientIds.Count == 0) return;

        try
        {
            await hub.Clients.Users(recipientIds)
                .SendAsync(NotificationEvents.MessageReceived, message);
        }
        catch (Exception ex)
        {
            // Повідомлення вже збережено. Офлайн-користувач підвантажить його через GET історії.
            logger.LogWarning(ex, "Не вдалося надіслати MessageReceived (чат {ChatId})", message.ChatId);
        }
    }
}