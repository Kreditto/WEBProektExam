using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using MongoDB.Bson;
using MongoDB.Driver;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Models;
using ProjectG.Services;

namespace ProjectG.Controllers;

[ApiController]
[Authorize]
[Route("api/chats")]
public class ChatsController(
    MongoDbContext db,
    ChatStore store,
    INotificationService notifier) : ControllerBase
{
    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;

    // GET /api/chats/{friendId}/messages?before={messageId}&limit=30
    [HttpGet("{friendId}/messages")]
    public async Task<IActionResult> History(
        string friendId,
        [FromQuery] string? before,
        [FromQuery] int limit = ChatRules.DefaultPageSize)
    {
        var me = CurrentUserId;
        var friend = await GetFriendAsync(me, friendId);
        if (friend is null)
        { return NotFound(new { message = "Цей користувач не у ваших друзях" }); }

        var page = await store.GetPageAsync(ChatRules.DirectKey(me, friend.Id), before, limit);
        return Ok(page.Select(m => m.ToDto(me, friend.Id, friend)));
    }

    // POST /api/chats/{friendId}/messages
    [HttpPost("{friendId}/messages")]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> SendText(string friendId, SendChatMessageRequest req)
    {
        var text = req.Text.Trim();
        if (text.Length == 0)
        { return BadRequest(new { message = "Повідомлення не може бути порожнім" }); }

        var friend = await GetFriendAsync(CurrentUserId, friendId);
        if (friend is null)
        { return NotFound(new { message = "Цей користувач не у ваших друзях" }); }

        return await SendAsync(friend, new ChatMessage
        {
            Kind = ChatMessageKind.Text,
            Text = text,
            ExpiresAt = DateTime.UtcNow + ChatRules.DirectTextTtl
        });
    }

    // POST /api/chats/{friendId}/invites 
    [HttpPost("{friendId}/invites")]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> SendInvite(string friendId, SendInviteRequest req)
    {
        var me = CurrentUserId;
        var friend = await GetFriendAsync(me, friendId);
        if (friend is null)
        { return NotFound(new { message = "Цей користувач не у ваших друзях" }); }

        var roomId = req.RoomId.Trim();
        if (!ObjectId.TryParse(roomId, out _))
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var room = await db.Rooms.Find(r => r.Id == roomId).FirstOrDefaultAsync();

        if (room is null || room.HostId != me || room.ExpiresAt <= DateTime.UtcNow)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        if (room.Status != RoomStatus.Waiting)
        { return Conflict(new { message = "Гра в цій кімнаті вже почалась" }); }

        await db.Rooms.UpdateOneAsync(
            r => r.Id == roomId,
            Builders<GameRoom>.Update.AddToSet(r => r.InvitedUserIds, friend.Id));

        var inviteExpires = DateTime.UtcNow + ChatRules.InviteTtl;

        return await SendAsync(friend, new ChatMessage
        {
            Kind = ChatMessageKind.Invite,
            InviteRoomId = roomId,
            InviteGameName = string.IsNullOrWhiteSpace(req.GameName) ? RoomRules.TicTacToeTitle : req.GameName.Trim(),
            // запрошення не живе довше ніж кімната яка чекає на гравця
            ExpiresAt = room.ExpiresAt < inviteExpires ? room.ExpiresAt : inviteExpires
        });
    }

    private async Task<IActionResult> SendAsync(User friend, ChatMessage message)
    {
        var me = CurrentUserId;

        var sender = await db.Users.Find(u => u.Id == me).FirstOrDefaultAsync();
        if (sender is null) { return Unauthorized(); }

        message.ChatKey = ChatRules.DirectKey(me, friend.Id);
        message.SenderId = me;
        await store.AddAsync(message);

        // другу
        await notifier.MessageReceivedAsync(new[] { friend.Id }, message.ToDto(friend.Id, me, sender));

        // мені
        return StatusCode(StatusCodes.Status201Created, message.ToDto(me, friend.Id, null));
    }



    // повертає друга лише якщо ви справді друзі
    private async Task<User?> GetFriendAsync(string me, string friendId)
    {
        if (!ObjectId.TryParse(friendId, out _) || friendId == me) { return null; }

        var key = Friendship.MakePairKey(me, friendId);
        var isFriend = await db.Friendships
            .Find(f => f.PairKey == key && f.Status == FriendshipStatus.Accepted)
            .AnyAsync();
        if (!isFriend) { return null; }

        return await db.Users.Find(u => u.Id == friendId).FirstOrDefaultAsync();
    }
}