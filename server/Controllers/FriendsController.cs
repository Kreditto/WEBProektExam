using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
[Route("api/friends")]
public class FriendsController(MongoDbContext db, INotificationService notifier) : ControllerBase
{
    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;

    // GET /api/friends — друзі
    [HttpGet]
    public async Task<IActionResult> GetFriends()
    {
        var me = CurrentUserId;

        var list = await db.Friendships
            .Find(f => f.Status == FriendshipStatus.Accepted && (f.RequesterId == me || f.AddresseeId == me))
            .ToListAsync();

        var friendIds = list.Select(f => f.RequesterId == me ? f.AddresseeId : f.RequesterId);
        var users = await LoadUsers(friendIds);

        return Ok(users.Values.OrderBy(u => u.DisplayName).Select(u => u.ToPublicDto()));
    }

    // GET /api/friends/requests/incoming 
    [HttpGet("requests/incoming")]
    public async Task<IActionResult> Incoming()
    {
        var me = CurrentUserId;

        var list = await db.Friendships
            .Find(f => f.AddresseeId == me && f.Status == FriendshipStatus.Pending)
            .SortByDescending(f => f.CreatedAt)
            .ToListAsync();

        var users = await LoadUsers(list.Select(f => f.RequesterId));

        return Ok(list.Where(f => users.ContainsKey(f.RequesterId))
        .Select(f => new FriendRequestDto(f.Id, users[f.RequesterId].ToPublicDto(), f.CreatedAt)));
    }

    // GET /api/friends/requests/outgoing 
    [HttpGet("requests/outgoing")]
    public async Task<IActionResult> Outgoing()
    {
        var me = CurrentUserId;

        var list = await db.Friendships
            .Find(f => f.RequesterId == me && f.Status == FriendshipStatus.Pending)
            .SortByDescending(f => f.CreatedAt)
            .ToListAsync();

        var users = await LoadUsers(list.Select(f => f.AddresseeId));

        return Ok(list.Where(f => users.ContainsKey(f.AddresseeId))
            .Select(f => new FriendRequestDto(f.Id, users[f.AddresseeId].ToPublicDto(), f.CreatedAt)));
    }

    // POST /api/friends/requests  
    [HttpPost("requests")]
    public async Task<IActionResult> SendRequest(SendFriendRequest req)
    {
        var me = CurrentUserId;
        var name = req.Username.Trim().TrimStart('@').ToLowerInvariant();

        var target = await db.Users.Find(u => u.Username == name).FirstOrDefaultAsync();
        if (target is null)
        { return NotFound(new { message = "Користувача не знайдено" }); }

        if (target.Id == me)
        { return BadRequest(new { message = "Не можна надіслати запит самому собі" }); }




        var key = Friendship.MakePairKey(me, target.Id);
        var existing = await db.Friendships.Find(f => f.PairKey == key).FirstOrDefaultAsync();

        if (existing is not null)
        {
            if (existing.Status == FriendshipStatus.Accepted)
            { return Conflict(new { message = "Ви вже друзі" }); }

            if (existing.RequesterId == me)
            { return Conflict(new { message = "Запит уже надіслано" }); }

            return Conflict(new { message = "Цей користувач уже надіслав вам запит. Прийміть його у вхідних" });
        }

        var friendship = new Friendship
        {
            RequesterId = me,
            AddresseeId = target.Id,
            PairKey = key
        };

        try { await db.Friendships.InsertOneAsync(friendship); }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return Conflict(new { message = "Запит уже існує" });
        }

        // povidomlenya v realnomu chasi
        var sender = await db.Users.Find(u => u.Id == me).FirstOrDefaultAsync();
        if (sender is not null)
        {
            await notifier.FriendRequestReceivedAsync(
                target.Id,
                new FriendRequestDto(friendship.Id, sender.ToPublicDto(), friendship.CreatedAt));
        }

        return StatusCode(StatusCodes.Status201Created,
            new { message = "Запит надіслано", requestId = friendship.Id });
    }

    // POST /api/friends/requests/{id}/accept 
    [HttpPost("requests/{id}/accept")]
    public async Task<IActionResult> Accept(string id)
    {
        if (!ObjectId.TryParse(id, out _)) { return NotFound(new { message = "Запит не знайдено" }); }
        var me = CurrentUserId;

        var result = await db.Friendships.UpdateOneAsync(
            f => f.Id == id && f.AddresseeId == me && f.Status == FriendshipStatus.Pending,
            Builders<Friendship>.Update
                .Set(f => f.Status, FriendshipStatus.Accepted)
                .Set(f => f.RespondedAt, (DateTime?)DateTime.UtcNow));

        if (result.ModifiedCount == 0) { return NotFound(new { message = "Запит не знайдено" }); }

        return NoContent();
    }

    // POST /api/friends/requests/{id}/decline 
    [HttpPost("requests/{id}/decline")]
    public async Task<IActionResult> Decline(string id)
    {
        if (!ObjectId.TryParse(id, out _)) { return NotFound(new { message = "Запит не знайдено" }); }
        var me = CurrentUserId;

        var result = await db.Friendships.DeleteOneAsync(
            f => f.Id == id && f.AddresseeId == me && f.Status == FriendshipStatus.Pending);

        if (result.DeletedCount == 0) { return NotFound(new { message = "Запит не знайдено" }); }

        return NoContent();
    }

    // DELETE /api/friends/requests/{id} 
    [HttpDelete("requests/{id}")]
    public async Task<IActionResult> Cancel(string id)
    {
        if (!ObjectId.TryParse(id, out _)) { return NotFound(new { message = "Запит не знайдено" }); }
        var me = CurrentUserId;

        var result = await db.Friendships.DeleteOneAsync(
            f => f.Id == id && f.RequesterId == me && f.Status == FriendshipStatus.Pending);

        if (result.DeletedCount == 0) { return NotFound(new { message = "Запит не знайдено" }); }

        return NoContent();
    }

    // DELETE /api/friends/{userId} 
    [HttpDelete("{userId}")]
    public async Task<IActionResult> RemoveFriend(string userId)
    {
        if (!ObjectId.TryParse(userId, out _)) { return NotFound(new { message = "Користувача не знайдено" }); }
        var key = Friendship.MakePairKey(CurrentUserId, userId);

        var result = await db.Friendships.DeleteOneAsync(
            f => f.PairKey == key && f.Status == FriendshipStatus.Accepted);

        if (result.DeletedCount == 0) { return NotFound(new { message = "Цей користувач не у ваших друзях" }); }

        return NoContent();
    }

    private async Task<Dictionary<string, User>> LoadUsers(IEnumerable<string> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) { return new Dictionary<string, User>(); }

        var users = await db.Users.Find(u => list.Contains(u.Id)).ToListAsync();
        return users.ToDictionary(u => u.Id);
    }
}