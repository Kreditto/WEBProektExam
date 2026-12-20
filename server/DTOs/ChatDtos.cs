using System.ComponentModel.DataAnnotations;
using ProjectG.Models;

namespace ProjectG.DTOs;

public class SendChatMessageRequest
{
    [Required(ErrorMessage = "Повідомлення не може бути порожнім")]
    [StringLength(ChatRules.MaxTextLength, ErrorMessage = "Повідомлення: до 1000 символів")]
    public string Text { get; set; } = string.Empty;
}

public class SendInviteRequest
{
    [Required(ErrorMessage = "Вкажіть кімнату")]
    [StringLength(64)]
    public string RoomId { get; set; } = string.Empty;

    [StringLength(100)]
    public string? GameName { get; set; }
}

// показуємо лише нік та аватар лише для співрозмовника
public record ChatSenderDto(string Username, string? AvatarUrl);

public record ChatInviteDto(string RoomId, string? GameName);

public record ChatMessageDto(
    string Id,
    string ChatId,          // чат друзів: ID друга; чат кімнати: ID кімнати
    string Kind,            // "text" або "invite"
    string? Text,
    ChatInviteDto? Invite,
    bool Mine,              // true, якщо повідомлення моє
    ChatSenderDto? Sender,  // null для моїх повідомлень
    DateTime CreatedAt,
    DateTime? ExpiresAt);

public static class ChatMappings
{
    // viewerId: для кого формуємо відповідь (від цього залежать Mine і Sender).
    public static ChatMessageDto ToDto(this ChatMessage m, string viewerId, string chatId, User? sender)
    {
        var mine = m.SenderId == viewerId;
        var isInvite = m.Kind == ChatMessageKind.Invite;

        return new ChatMessageDto(
            m.Id,
            chatId,
            isInvite ? "invite" : "text",
            m.Text,
            isInvite ? new ChatInviteDto(m.InviteRoomId ?? string.Empty, m.InviteGameName) : null,
            mine,
            mine || sender is null ? null : new ChatSenderDto(sender.Username, sender.AvatarUrl),
            m.CreatedAt,
            m.ExpiresAt);
    }
}