using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using MongoDB.Bson;
using MongoDB.Driver;
using ProjectG.Data;
using ProjectG.DTOs;
using ProjectG.Games;
using ProjectG.Models;
using ProjectG.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ProjectG.Controllers;

// запрошення надсилається через чат
[ApiController]
[Authorize]
[Route("api/rooms")]
public class RoomsController(MongoDbContext db, INotificationService notifier) : ControllerBase
{
    private string CurrentUserId => User.FindFirst(JwtRegisteredClaimNames.Sub)!.Value;

    // POST /api/rooms: створити кімнату
    [HttpPost]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Create(
    [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateRoomRequest? req)
    {
        var gameType = req?.GameType ?? RoomRules.TicTacToeType;
        if (gameType != RoomRules.TicTacToeType && gameType != RoomRules.ConnectFourType)
        { return BadRequest(new { message = "Невідомий тип гри" }); }

        var me = CurrentUserId;
        var now = DateTime.UtcNow;

        var open = await db.Rooms.CountDocumentsAsync( r => r.HostId == me && r.Status != RoomStatus.Finished && r.ExpiresAt > now);
        if (open >= RoomRules.MaxOpenRoomsPerHost)
        { return Conflict(new { message = "Забагато відкритих кімнат. Завершіть одну з них" }); }

        var room = new GameRoom
        {
            HostId = me,
            CreatedAt = now,
            UpdatedAt = now,
            GameType = gameType,
            Board = gameType == RoomRules.ConnectFourType ? ConnectFour.EmptyBoard : TicTacToe.EmptyBoard,
            ExpiresAt = now + RoomRules.WaitingTtl,
        };
        await db.Rooms.InsertOneAsync(room);

        return StatusCode(StatusCodes.Status201Created, room.ToState(me, null));
    }

    // GET /api/rooms/active: кккімнати гравнця де гра ще не завершилась
    [HttpGet("active")]
    public async Task<IActionResult> Active()
    {
        var me = CurrentUserId;
        var now = DateTime.UtcNow;

        var rooms = await db.Rooms
            .Find(r => (r.HostId == me || r.GuestId == me)
                       && r.Status != RoomStatus.Finished
                       && r.ExpiresAt > now)
            .SortByDescending(r => r.UpdatedAt)
            .Limit(10)
            .ToListAsync();

        var users = await LoadUsers(rooms.Select(r => r.OpponentOf(me)).OfType<string>());

        return Ok(rooms.Select(r =>
        {
            var opponentId = r.OpponentOf(me);
            return r.ToState(me, opponentId is not null && users.TryGetValue(opponentId, out var u) ? u : null);
        }));
    }

    // GET /api/rooms/{id}: поточний стан (аля для повторного входу)
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(string id)
    {
        var me = CurrentUserId;
        var room = await FindMemberRoomAsync(id, me);
        if (room is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var opponentId = room.OpponentOf(me);
        User? opponent = opponentId is null ? null : await db.Users.Find(u => u.Id == opponentId).FirstOrDefaultAsync();

        return Ok(room.ToState(me, opponent));
    }

    // POST /api/rooms/{id}/join
    [HttpPost("{id}/join")]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Join(string id)
    {
        var me = CurrentUserId;
        var room = await FindRoomAsync(id);
        if (room is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        //повторний вхід
        if (room.IsMember(me))
        { return Ok(await PublishAsync(room, me, notify: false)); }

        // тікі для запрошенних
        if (!room.InvitedUserIds.Contains(me))
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        if (room.Status != RoomStatus.Waiting || room.GuestId is not null)
        { return Conflict(new { message = "Гра в цій кімнаті вже почалась" }); }

        // рандомайзер ролей
        var hostIsX = Random.Shared.Next(2) == 0;
        var now = DateTime.UtcNow;

        var update = Builders<GameRoom>.Update
            .Set(r => r.GuestId, me)
            .Set(r => r.Status, RoomStatus.Playing)
            .Set(r => r.XPlayerId, hostIsX ? room.HostId : me)
            .Set(r => r.OPlayerId, hostIsX ? me : room.HostId)
            .Set(r => r.TurnMark, TicTacToe.X)
            .Set(r => r.UpdatedAt, now)
            .Set(r => r.ExpiresAt, now + RoomRules.PlayingTtl)
            .Inc(r => r.Version, 1);

        // двоє запрошених не приєднаються одночасно завдякі фільтру
        var joined = await db.Rooms.FindOneAndUpdateAsync(
            r => r.Id == room.Id && r.Version == room.Version && r.GuestId == null && r.Status == RoomStatus.Waiting,
            update,
            new FindOneAndUpdateOptions<GameRoom> { ReturnDocument = ReturnDocument.After });

        if (joined is null)
        { return Conflict(new { message = "Не вдалося приєднатися. Спробуйте ще раз" }); }

        return Ok(await PublishAsync(joined, me, notify: true));
    }

    // POST /api/rooms/{id}/moves  
    [HttpPost("{id}/moves")]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Move(string id, MoveRequest req)
    {
        var me = CurrentUserId;
        var room = await FindMemberRoomAsync(id, me);
        if (room is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        if (room.Status == RoomStatus.Waiting)
        { return Conflict(new { message = "Чекаємо на суперника" }); }
        if (room.Status == RoomStatus.Finished)
        { return Conflict(new { message = "Гру завершено" }); }

        var mark = room.MarkOf(me);
        if (mark is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var isConnectFour = room.GameType == RoomRules.ConnectFourType;
        var position = isConnectFour ? req.Column : req.Cell;

        if (position is null)
        { return BadRequest(new { message = isConnectFour ? "Вкажіть колонку" : "Вкажіть клітинку" }); }

        var outcome = isConnectFour
            ? ConnectFour.TryMove(room.Board, room.TurnMark, mark, position.Value)
            : TicTacToe.TryMove(room.Board, room.TurnMark, mark, position.Value);

        if (!outcome.Ok)
        {
            var message = outcome.Error switch
            {
                MoveError.NotYourTurn => "Зараз не ваш хід",
                MoveError.CellTaken => isConnectFour ? "Ця колонка вже заповнена" : "Ця клітинка вже зайнята",
                _ => isConnectFour ? "Некоректна колонка" : "Некоректна клітинка"
            };
            return outcome.Error == MoveError.OutOfRange ? BadRequest(new { message }) : Conflict(new { message });
        }

        var finished = outcome.Result != RoomResult.None;
        var now = DateTime.UtcNow;

        var update = Builders<GameRoom>.Update
            .Set(r => r.Board, outcome.Board)
            .Set(r => r.TurnMark, outcome.NextTurn)
            .Set(r => r.Result, outcome.Result)
            .Set(r => r.WinLine, outcome.WinLine)
            .Set(r => r.EndReason, !finished ? null : (outcome.Result == RoomResult.Draw ? EndReasons.Draw : EndReasons.Line))
            .Set(r => r.Status, finished ? RoomStatus.Finished : RoomStatus.Playing)
            .Set(r => r.UpdatedAt, now)
            .Set(r => r.ExpiresAt, now + (finished ? RoomRules.FinishedTtl : RoomRules.PlayingTtl))
            .Inc(r => r.Version, 1);

        // анті подвійний клік
        var updated = await db.Rooms.FindOneAndUpdateAsync(
            r => r.Id == room.Id && r.Version == room.Version && r.Status == RoomStatus.Playing,
            update,
            new FindOneAndUpdateOptions<GameRoom> { ReturnDocument = ReturnDocument.After });

        if (updated is null)
        { return Conflict(new { message = "Стан гри змінився. Оновіть кімнату" }); }

        return Ok(await PublishAsync(updated, me, notify: true));
    }

    // POST /api/rooms/{id}/leave
    [HttpPost("{id}/leave")]
    [EnableRateLimiting("chat")]
    public async Task<IActionResult> Leave(string id)
    {
        var me = CurrentUserId;
        var room = await FindMemberRoomAsync(id, me);
        if (room is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        if (room.Status == RoomStatus.Finished)
        { return Ok(await PublishAsync(room, me, notify: false)); }

        if (room.Status == RoomStatus.Waiting)
        {
            // умова не дозволить видалити кімнату до яко зараз хтось приєднався
            var deleted = await db.Rooms.DeleteOneAsync( r => r.Id == room.Id && r.Status == RoomStatus.Waiting);

            if (deleted.DeletedCount == 0)
            { return Conflict(new { message = "Стан кімнати змінився. Спробуйте ще раз" }); }

            return NoContent();
        }

        var myMark = room.MarkOf(me);
        if (myMark is null)
        { return NotFound(new { message = "Кімнату не знайдено" }); }

        var result = myMark == TicTacToe.X ? RoomResult.OWins : RoomResult.XWins;
        var now = DateTime.UtcNow;

        var update = Builders<GameRoom>.Update
            .Set(r => r.Result, result)
            .Set(r => r.WinLine, (int[]?)null)
            .Set(r => r.EndReason, EndReasons.Forfeit)
            .Set(r => r.Status, RoomStatus.Finished)
            .Set(r => r.UpdatedAt, now)
            .Set(r => r.ExpiresAt, now + RoomRules.FinishedTtl)
            .Inc(r => r.Version, 1);

        var forfeited = await db.Rooms.FindOneAndUpdateAsync(
            r => r.Id == room.Id && r.Version == room.Version && r.Status == RoomStatus.Playing,
            update,
            new FindOneAndUpdateOptions<GameRoom> { ReturnDocument = ReturnDocument.After });

        if (forfeited is null)
        { return Conflict(new { message = "Стан гри змінився. Оновіть кімнату" }); }

        return Ok(await PublishAsync(forfeited, me, notify: true));
    }


    // формує стан для кожного гравця
    private async Task<RoomStateDto> PublishAsync(GameRoom room, string viewerId, bool notify)
    {
        var memberIds = new[] { room.HostId, room.GuestId }.OfType<string>().ToList();
        var users = await LoadUsers(memberIds);

        RoomStateDto? mine = null;
        foreach (var memberId in memberIds)
        {
            var opponentId = room.OpponentOf(memberId);
            var state = room.ToState(
                memberId,
                opponentId is not null && users.TryGetValue(opponentId, out var u) ? u : null);

            if (memberId == viewerId) { mine = state; }
            if (notify) { await notifier.RoomUpdatedAsync(memberId, state); }
        }

        return mine!;
    }

    private async Task<GameRoom?> FindRoomAsync(string id)
    {
        // Без цієї перевірки драйвер MongoDB кине виняток на «неправильному» ID.
        if (!ObjectId.TryParse(id, out _)) { return null; }

        var room = await db.Rooms.Find(r => r.Id == id).FirstOrDefaultAsync();

        // MongoDB видаляє прострочені кімнати з затримкою до ~60 с, тому ховаємо їх одразу.
        return room is null || room.ExpiresAt <= DateTime.UtcNow ? null : room;
    }

    private async Task<GameRoom?> FindMemberRoomAsync(string id, string userId)
    {
        var room = await FindRoomAsync(id);
        return room is not null && room.IsMember(userId) ? room : null;
    }

    private async Task<Dictionary<string, User>> LoadUsers(IEnumerable<string> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) { return new Dictionary<string, User>(); }

        var users = await db.Users.Find(u => list.Contains(u.Id)).ToListAsync();
        return users.ToDictionary(u => u.Id);
    }
}