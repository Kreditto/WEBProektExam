using Microsoft.Extensions.Options;
using MongoDB.Driver;
using ProjectG.Models;

namespace ProjectG.Data;

public class MongoSettings
{
    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "projectg";
}

public class MongoDbContext
{
    public IMongoCollection<User> Users { get; }
    public IMongoCollection<RefreshToken> RefreshTokens { get; }
    public IMongoCollection<Friendship> Friendships { get; }
    public IMongoCollection<ChatMessage> Messages { get; }
    public IMongoCollection<GameRoom> Rooms { get; }

    public MongoDbContext(IOptions<MongoSettings> options)
    {
        var s = options.Value;
        var db = new MongoClient(s.ConnectionString).GetDatabase(s.DatabaseName);

        Users = db.GetCollection<User>("users");
        RefreshTokens = db.GetCollection<RefreshToken>("refreshTokens");
        Friendships = db.GetCollection<Friendship>("friendships");
        Messages = db.GetCollection<ChatMessage>("messages");
        Rooms = db.GetCollection<GameRoom>("rooms");
    }

    public async Task EnsureIndexesAsync()
    {
        var unique = new CreateIndexOptions { Unique = true };

        await Users.Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<User>(Builders<User>.IndexKeys.Ascending(u => u.Email), unique),
            new CreateIndexModel<User>(Builders<User>.IndexKeys.Ascending(u => u.Username), unique)
        });

        await RefreshTokens.Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<RefreshToken>(Builders<RefreshToken>.IndexKeys.Ascending(t => t.TokenHash), unique),
            new CreateIndexModel<RefreshToken>(Builders<RefreshToken>.IndexKeys.Ascending(t => t.UserId)),
            // TTL: MongoDB сам видаляє refresh-токени після ExpiresAt, база не розростається.
            new CreateIndexModel<RefreshToken>(
                Builders<RefreshToken>.IndexKeys.Ascending(t => t.ExpiresAt),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero })
        });

        await Friendships.Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<Friendship>(Builders<Friendship>.IndexKeys.Ascending(f => f.PairKey), unique),
            new CreateIndexModel<Friendship>(Builders<Friendship>.IndexKeys.Ascending(f => f.AddresseeId).Ascending(f => f.Status)),
            new CreateIndexModel<Friendship>(Builders<Friendship>.IndexKeys.Ascending(f => f.RequesterId).Ascending(f => f.Status))
        });

        await Messages.Indexes.CreateManyAsync(new[]
        {
            // Історія чату: за ключем чату від нових до старих
            new CreateIndexModel<ChatMessage>(Builders<ChatMessage>.IndexKeys.Ascending(m => m.ChatKey).Descending(m => m.Id)),
            // TTL: MongoDB сам видаляє повідомлення після ExpiresAt (перевірка раз на ~60 с).
            // Документи без ExpiresAt не видаляються.
            new CreateIndexModel<ChatMessage>(
                Builders<ChatMessage>.IndexKeys.Ascending(m => m.ExpiresAt),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero })
        });

        await Rooms.Indexes.CreateManyAsync(new[]
        {
            // Пошук моїх активних кімнат і ліміт відкритих кімнат господаря
            new CreateIndexModel<GameRoom>(Builders<GameRoom>.IndexKeys.Ascending(r => r.HostId).Ascending(r => r.Status)),
            new CreateIndexModel<GameRoom>(Builders<GameRoom>.IndexKeys.Ascending(r => r.GuestId).Ascending(r => r.Status)),
            // TTL: MongoDB сама видаляє покинуті й завершені кімнати.
            new CreateIndexModel<GameRoom>(
                Builders<GameRoom>.IndexKeys.Ascending(r => r.ExpiresAt),
                new CreateIndexOptions { ExpireAfter = TimeSpan.Zero })
        });
    }
}