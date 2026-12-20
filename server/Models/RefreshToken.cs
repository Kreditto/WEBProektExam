using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ProjectG.Models;

public class RefreshToken
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();
    public string TokenHash { get; set; } = string.Empty;

    [BsonRepresentation(BsonType.ObjectId)]
    public string UserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    [BsonIgnore] public bool IsRevoked => RevokedAt != null;
    [BsonIgnore] public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    [BsonIgnore] public bool IsActive => !IsRevoked && !IsExpired;
}