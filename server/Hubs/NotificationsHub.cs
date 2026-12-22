using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ProjectG.Hubs;

// Хаб лише тримає з'єднання. Клієнт не викликає методів на сервері:
// усі події надсилає сервер через INotificationService.
[Authorize]
public class NotificationsHub : Hub
{
}

public static class NotificationEvents
{
    public const string FriendRequestReceived = "FriendRequestReceived";
    public const string MessageReceived = "MessageReceived";
    public const string RoomUpdated = "RoomUpdated";
}
