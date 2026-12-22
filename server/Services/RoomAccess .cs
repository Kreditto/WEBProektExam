using MongoDB.Bson;
using MongoDB.Driver;
using ProjectG.Data;

namespace ProjectG.Services;

public interface IRoomAccess
{
    Task<IReadOnlyList<string>> GetMemberIdsAsync(string roomId);
}

public class MongoRoomAccess(MongoDbContext db) : IRoomAccess
{
    public async Task<IReadOnlyList<string>> GetMemberIdsAsync(string roomId)
    {
        var members = new List<string>();

        // Без цієї перевірки драйвер MongoDB кине виняток на «неправильному» ID.
        if (!ObjectId.TryParse(roomId, out _)) { return members; }

        var room = await db.Rooms.Find(r => r.Id == roomId).FirstOrDefaultAsync();
        if (room is null || room.ExpiresAt <= DateTime.UtcNow) { return members; }

        members.Add(room.HostId);
        if (room.GuestId is not null) { members.Add(room.GuestId); }
        return members;
    }
}