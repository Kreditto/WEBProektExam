using MongoDB.Bson;
using MongoDB.Driver;
using ProjectG.Data;
using ProjectG.Models;

namespace ProjectG.Services;

// Робота з повідомленнями в MongoDB
public class ChatStore(MongoDbContext db)
{
    // Сторінка історії від старих до нових.
    // before: ID повідомлення; повертаємо лише старіші за нього (для підвантаження при прокрутці вгору).
    public async Task<List<ChatMessage>> GetPageAsync(string chatKey, string? before, int limit)
    {
        var f = Builders<ChatMessage>.Filter;

        // MongoDB видаляє прострочені документи раз на ~60 с, тому додатково ховаємо їх одразу.
        var filter = f.Eq(m => m.ChatKey, chatKey)
                     & (f.Eq(m => m.ExpiresAt, null) | f.Gt(m => m.ExpiresAt, (DateTime?)DateTime.UtcNow));

        if (before is not null && ObjectId.TryParse(before, out _))
            filter &= f.Lt(m => m.Id, before);

        limit = Math.Clamp(limit, 1, ChatRules.MaxPageSize);

        var page = await db.Messages
            .Find(filter)
            .SortByDescending(m => m.Id)
            .Limit(limit)
            .ToListAsync();

        page.Reverse();
        return page;
    }

    public Task AddAsync(ChatMessage message) => db.Messages.InsertOneAsync(message);
}