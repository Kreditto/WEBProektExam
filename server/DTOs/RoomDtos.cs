using System.ComponentModel.DataAnnotations;
using ProjectG.Games;
using ProjectG.Models;

namespace ProjectG.DTOs;

public class CreateRoomRequest
{
    public string? GameType { get; set; }
}

public class MoveRequest
{
    // хрестики-нолики
    [Range(0, 8, ErrorMessage = "Клітинка: число від 0 до 8")]
    public int? Cell { get; set; }

    // чотири в ряд
    [Range(0, 6, ErrorMessage = "Колонка: число від 0 до 6")]
    public int? Column { get; set; }
}

//суперник
public record RoomPlayerDto(string Username, string? AvatarUrl, string? Mark);

// стан кімнати очима гравця 
public record RoomStateDto(
    string Id,
    string GameType,
    string Status,            
    string?[] Board,          
    string? YourMark,         
    string? TurnMark,         
    bool YourTurn,
    string? Result,           
    int[]? WinLine,           
    string? EndReason,        
    bool IsHost,
    RoomPlayerDto? Opponent,  
    long Version,
    DateTime UpdatedAt,
    DateTime ExpiresAt);

public static class RoomMappings
{
    public static RoomStateDto ToState(this GameRoom r, string viewerId, User? opponent)
    {
        var yourMark = r.MarkOf(viewerId);
        var playing = r.Status == RoomStatus.Playing;

        string? opponentMark = yourMark is null
            ? null
            : (yourMark == TicTacToe.X ? TicTacToe.O : TicTacToe.X);

        string? result = r.Result switch
        {
            RoomResult.Draw => "draw",
            RoomResult.XWins => yourMark == TicTacToe.X ? "win" : "lose",
            RoomResult.OWins => yourMark == TicTacToe.O ? "win" : "lose",
            _ => null
        };

        var board = r.Board.Select(c => c == '.' ? null : c.ToString()).ToArray();

        return new RoomStateDto(
            r.Id,
            r.GameType,
            r.Status.ToString().ToLowerInvariant(),
            board,
            yourMark,
            playing ? r.TurnMark : null,
            playing && yourMark is not null && r.TurnMark == yourMark,
            result,
            r.WinLine,
            r.EndReason,
            r.HostId == viewerId,
            opponent is null ? null : new RoomPlayerDto(opponent.Username, opponent.AvatarUrl, opponentMark),
            r.Version,
            r.UpdatedAt,
            r.ExpiresAt);
    }
}