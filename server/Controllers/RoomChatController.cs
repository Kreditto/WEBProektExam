using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using MongoDB.Driver;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Models;
using ProjectG.Services;

namespace ProjectG.Controllers;

[ApiController]
[Authorize]
[Route("api/rooms/{roomId}/messages")]
public class RoomChatController(
    MongoDbContext db,
    ChatStore store,
    IRoomAccess rooms,
    INotificationService notifier) : ControllerBase
{
    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;

    // GET /api/rooms/{roomId}/messages?before={messageId}&limit=30
    [HttpGet]
    public async Task<IActionResult> History(
        string roomId,
        [FromQuery] string? before,
        [FromQuery] int limit = ChatRules.DefaultPageSize)
    {
        var me = CurrentUserId;
        var members = await rooms.GetMemberIdsAsync(roomId);
        if (!members.Contains(me))
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var page = await store.GetPageAsync(ChatRules.RoomKey(roomId), before, limit);
        var senders = await LoadUsers(page.Select(m => m.SenderId));

        return Ok(page.Select(m =>  m.ToDto(me, roomId, senders.TryGetValue(m.SenderId, out var u) ? u : null)));
    }

    // POST /api/rooms/{roomId}/messages
    [HttpPost]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Send(string roomId, SendChatMessageRequest req)
    {
        var text = req.Text.Trim();
        if (text.Length == 0)
        { return BadRequest(new { message = "Повідомлення не може бути порожнім" }); }

        var me = CurrentUserId;
        var members = await rooms.GetMemberIdsAsync(roomId);
        if (!members.Contains(me))
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var sender = await db.Users.Find(u => u.Id == me).FirstOrDefaultAsync();
        if (sender is null) { return Unauthorized(); }

        var message = new ChatMessage
        {
            ChatKey = ChatRules.RoomKey(roomId),
            SenderId = me,
            Kind = ChatMessageKind.Text,
            Text = text,
            ExpiresAt = DateTime.UtcNow + ChatRules.RoomMessageTtl
        };
        await store.AddAsync(message);

        // повідомлення про нове соо
        var recipients = members.Where(id => id != me).ToList();
        if (recipients.Count > 0)
        {
            await notifier.MessageReceivedAsync(recipients, message.ToDto(recipients[0], roomId, sender));
        }

        return StatusCode(StatusCodes.Status201Created, message.ToDto(me, roomId, null));
    }

    private async Task<Dictionary<string, User>> LoadUsers(IEnumerable<string> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) { return new Dictionary<string, User>(); }

        var users = await db.Users.Find(u => list.Contains(u.Id)).ToListAsync();
        return users.ToDictionary(u => u.Id);
    }
}