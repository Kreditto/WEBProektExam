namespace ProjectG.Models;

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty; // унікальний нік для зарошення у друзі
    public string DisplayName { get; set; } = string.Empty; // імя для відображення 
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    // public string? Bio { get; set; }
    // public string? AvatarUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<RefreshToken> RefreshTokens { get; set; } = new();
    //public List<Friendship> SentFriendRequests { get; set; } = new();
    //public List<Friendship> ReceivedFriendRequests { get; set; } = new();
}