using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ProjectG.Models;

public enum FriendshipStatus
{
    Pending = 0,
    Accepted = 1
}

public class Friendship
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = ObjectId.GenerateNewId().ToString();
    [BsonRepresentation(BsonType.ObjectId)]
    public string RequesterId { get; set; } = string.Empty;
    [BsonRepresentation(BsonType.ObjectId)]
    public string AddresseeId { get; set; } = string.Empty;
    public string PairKey { get; set; } = string.Empty;// унікальний індекс для пар
    [BsonRepresentation(BsonType.String)]
    public FriendshipStatus Status { get; set; } = FriendshipStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAt { get; set; }
    public static string MakePairKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"{a}_{b}" : $"{b}_{a}";
}