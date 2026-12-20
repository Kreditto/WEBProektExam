using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ProjectG.Models;

public enum ChatMessageKind { Text, Invite }

public class ChatMessage
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;
    // Ключ чату: "dm:{pairKey}" для чату друзів або "room:{roomId}" для чату кімнати гри.
    public string ChatKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    [BsonRepresentation(BsonType.String)]
    public ChatMessageKind Kind { get; set; } = ChatMessageKind.Text;
    public string? Text { get; set; }
    // запрошення 
    public string? InviteRoomId { get; set; }
    public string? InviteGameName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Коли MongoDB має видалити повідомлення (TTL-індекс). Якщо null, повідомлення не видаляється.
    public DateTime? ExpiresAt { get; set; }
}

// ------------- Правила чату --------------
public static class ChatRules
{
    public const int MaxTextLength = 1000;
    public const int DefaultPageSize = 30;
    public const int MaxPageSize = 100;

    // скільки живуть повідомлення
    public static readonly TimeSpan DirectTextTtl = TimeSpan.FromDays(30);
    public static readonly TimeSpan InviteTtl = TimeSpan.FromHours(1);
    public static readonly TimeSpan RoomMessageTtl = TimeSpan.FromHours(24);

    public static string DirectKey(string userA, string userB) => $"dm:{Friendship.MakePairKey(userA, userB)}";
    public static string RoomKey(string roomId) => $"room:{roomId}";
}