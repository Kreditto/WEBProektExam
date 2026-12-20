using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ProjectG.Models;

public class User
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();
    public string Username { get; set; } = string.Empty; // унікальний нік для зарошення у друзі
    public string DisplayName { get; set; } = string.Empty;  // імя для відображення 
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? Bio { get; set; }
    public string? AvatarUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
