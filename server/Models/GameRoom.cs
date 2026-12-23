using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using ProjectG.Games;

namespace ProjectG.Models;

public enum RoomStatus { Waiting, Playing, Finished }
public enum RoomResult { None, XWins, OWins, Draw }

public class GameRoom
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;
    public string GameType { get; set; } = RoomRules.TicTacToeType;
    public string HostId { get; set; } = string.Empty;
    public string? GuestId { get; set; }
    public List<string> InvitedUserIds { get; set; } = [];
    [BsonRepresentation(BsonType.String)]
    public RoomStatus Status { get; set; } = RoomStatus.Waiting;
    public string Board { get; set; } = TicTacToe.EmptyBoard;
    public string? XPlayerId { get; set; }
    public string? OPlayerId { get; set; }
    public string TurnMark { get; set; } = TicTacToe.X;
    [BsonRepresentation(BsonType.String)]
    public RoomResult Result { get; set; } = RoomResult.None;
    public int[]? WinLine { get; set; }
    public string? EndReason { get; set; }

    // Збільшується при кожній зміні. Захищає від одночасних запитів і дає фронтенду змогу відкинути застарілу подію SignalR.
    public long Version { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Коли MongoDB має видалити кімнату (TTL-індекс).
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow;

    public bool IsMember(string userId) =>  userId == HostId || (GuestId is not null && userId == GuestId);

    public string? OpponentOf(string userId) =>  userId == HostId ? GuestId : (GuestId is not null && userId == GuestId ? HostId : null);

    public string? MarkOf(string userId) => userId == XPlayerId ? TicTacToe.X : (userId == OPlayerId ? TicTacToe.O : null);
}

public static class EndReasons
{
    public const string Line = "line";
    public const string Draw = "draw";
    public const string Forfeit = "forfeit";
}

public static class RoomRules
{
    // ----------- Types of games-------------- 

    // хрестики-нолики
    public const string TicTacToeType = "tictactoe";
    public const string TicTacToeTitle = "Хрестики-нолики";

    // чотири в ряд
    public const string ConnectFourType = "connect-four";
    public const string ConnectFourTitle = "Чотири в ряд";


    // ----------- Types of games-------------- 


    public static string TitleFor(string gameType) => gameType == ConnectFourType ? ConnectFourTitle : TicTacToeTitle;
    
    // Скільки кімнат, що ще не завершились, може створити один гравець.
    public const int MaxOpenRoomsPerHost = 3;

    // Скільки живе кімната (оновлюється при кожній зміні)
    public static readonly TimeSpan WaitingTtl = TimeSpan.FromHours(1);
    public static readonly TimeSpan PlayingTtl = TimeSpan.FromHours(2);
    public static readonly TimeSpan FinishedTtl = TimeSpan.FromMinutes(30);
}