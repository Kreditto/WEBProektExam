using ProjectG.Models;

namespace ProjectG.Games;

public enum MoveError { None, OutOfRange, NotYourTurn, CellTaken }

// Результат спроби ходу. Якщо Error != None, решта полів нічого не означає.
public readonly record struct MoveOutcome(
    MoveError Error,
    string Board,
    string NextTurn,
    RoomResult Result,
    int[]? WinLine)
{
    public bool Ok => Error == MoveError.None;
}

// Чисті правила гри без бази даних і SignalR: легко перевірити окремо.
// Поле зберігається рядком із 9 символів: '.' порожня клітинка, 'X' або 'O'.
// Нумерація клітинок:  0 1 2
//                      3 4 5
//                      6 7 8
public static class TicTacToe
{
    public const string X = "X";
    public const string O = "O";
    public const string EmptyBoard = ".........";
    public const int Cells = 9;
    private const char Empty = '.';

    private static readonly int[][] Lines =
    [
        [0, 1, 2], [3, 4, 5], [6, 7, 8],   // рядки
        [0, 3, 6], [1, 4, 7], [2, 5, 8],   // стовпці
        [0, 4, 8], [2, 4, 6]               // діагоналі
    ];








    //перевірка статусу гри
    public static (RoomResult Result, int[]? Line) Evaluate(string board)
    {
        foreach (var line in Lines)
        {
            var c = board[line[0]];
            if (c != Empty && c == board[line[1]] && c == board[line[2]])
            {
                return (c == 'X' ? RoomResult.XWins : RoomResult.OWins, line.ToArray());
            }
        }

        if (board.Contains(Empty))
        {
            return (RoomResult.None, null);
        }

        return (RoomResult.Draw, null);
    }


    // перевіряє хід 
    public static MoveOutcome TryMove(string board, string turnMark, string playerMark, int cell)
    {
        if (cell < 0 || cell >= Cells)
        { return Fail(MoveError.OutOfRange, board, turnMark); }

        if (playerMark != turnMark)
        { return Fail(MoveError.NotYourTurn, board, turnMark); }

        if (board[cell] != Empty)
        { return Fail(MoveError.CellTaken, board, turnMark); }

        var chars = board.ToCharArray();
        chars[cell] = playerMark[0];
        var next = new string(chars);

        var (result, line) = Evaluate(next);
        var nextTurn = result == RoomResult.None
            ? (turnMark == X ? O : X)
            : turnMark;

        return new MoveOutcome(MoveError.None, next, nextTurn, result, line);
    }

    private static MoveOutcome Fail(MoveError error, string board, string turnMark) => new(error, board, turnMark, RoomResult.None, null);
}