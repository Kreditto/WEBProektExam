using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using MongoDB.Bson;
using MongoDB.Driver;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Models;

namespace ProjectG.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController(MongoDbContext db) : ControllerBase
{
    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;

    // GET /api/users/search?query=--- - пошук
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string? query)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length < 2)
        { return BadRequest(new { message = "Введіть щонайменше 2 символи" }); }

        var me = CurrentUserId;
        var rx = new BsonRegularExpression(Regex.Escape(q), "i"); // бехз врахування регістру
        var f = Builders<User>.Filter;
        var filter = f.Ne(u => u.Id, me) &
                     (f.Regex(u => u.Username, rx) | f.Regex(u => u.DisplayName, rx));

        var users = await db.Users.Find(filter)
            .SortBy(u => u.Username)
            .Limit(20)
            .ToListAsync();

        var keys = users.Select(u => Friendship.MakePairKey(me, u.Id)).ToList();
        var relations = await db.Friendships.Find(x => keys.Contains(x.PairKey)).ToListAsync();

        var result = users.Select(u => new UserSearchResultDto(
            u.Id, u.Username, u.DisplayName, u.AvatarUrl,
            StatusFor(me, u.Id, relations)));

        return Ok(result);
    }

    // GET /api/users/anna_test — публичный профиль
    [HttpGet("{username}")]
    public async Task<IActionResult> GetProfile(string username)
    {
        var me = CurrentUserId;
        var name = username.Trim().ToLowerInvariant();

        var user = await db.Users.Find(u => u.Username == name).FirstOrDefaultAsync();
        if (user is null)
        { return NotFound(new { message = "Користувача не знайдено" }); }

        var status = "self";
        if (user.Id != me)
        {
            var key = Friendship.MakePairKey(me, user.Id);
            var relations = await db.Friendships.Find(x => x.PairKey == key).ToListAsync();
            status = StatusFor(me, user.Id, relations);
        }

        return Ok(new PublicProfileDto(
            user.Id, user.Username, user.DisplayName, user.Bio, user.AvatarUrl, status));
    }

    // PUT /api/users/me — обновить свой профиль
    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe(UpdateProfileRequest req)
    {
        var me = CurrentUserId;
        var user = await db.Users.Find(u => u.Id == me).FirstOrDefaultAsync();
        if (user is null) { return Unauthorized(); }

        user.DisplayName = req.DisplayName.Trim();
        user.Bio = string.IsNullOrWhiteSpace(req.Bio) ? null : req.Bio.Trim();
        user.AvatarUrl = string.IsNullOrWhiteSpace(req.AvatarUrl) ? null : req.AvatarUrl.Trim();

        await db.Users.ReplaceOneAsync(u => u.Id == me, user);
        return Ok(user.ToDto());
    }

    private static string StatusFor(string me, string otherId, List<Friendship> relations)
    {
        var key = Friendship.MakePairKey(me, otherId);
        var f = relations.FirstOrDefault(r => r.PairKey == key);

        if (f is null) { return "none"; }
        if (f.Status == FriendshipStatus.Accepted) { return "friends"; }
        return f.RequesterId == me ? "request_sent" : "request_received";
    }
}