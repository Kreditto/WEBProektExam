using ProjectG.Models;

namespace ProjectG.Games;

// Поле: рядок із 42 символів ('.', 'X', 'O'), 6 рядків по 7 колонок.
// index = row * 7 + column, row 0: верхній рядок.
public static class ConnectFour
{
    public const int Columns = 7;
    public const int Rows = 6;
    public const int Cells = Columns * Rows;
    private const char Empty = '.';

    public static readonly string EmptyBoard = new(Empty, Cells);

    // усі можливі четвірки клітинок
    private static readonly int[][] Lines = BuildLines();

    private static int[][] BuildLines()
    {
        // горизонталь / вертикаль / дві діагоналі
        (int Row, int Col)[] directions = [(0, 1), (1, 0), (1, 1), (1, -1)];
        var lines = new List<int[]>();

        for (var row = 0; row < Rows; row++)
            for (var col = 0; col < Columns; col++)
                foreach (var d in directions)
                {
                    var endRow = row + 3 * d.Row;
                    var endCol = col + 3 * d.Col;
                    if (endRow >= Rows || endCol < 0 || endCol >= Columns) { continue; }

                    lines.Add(Enumerable.Range(0, 4)
                        .Select(i => (row + i * d.Row) * Columns + col + i * d.Col)
                        .ToArray());
                }

        return lines.ToArray();
    }

    public static (RoomResult Result, int[]? Line) Evaluate(string board)
    {
        foreach (var line in Lines)
        {
            var c = board[line[0]];
            if (c != Empty && line.All(i => board[i] == c))
            {
                return (c == 'X' ? RoomResult.XWins : RoomResult.OWins, line.ToArray());
            }
        }

        return (board.Contains(Empty) ? RoomResult.None : RoomResult.Draw, null);
    }

    public static MoveOutcome TryMove(string board, string turnMark, string playerMark, int column)
    {
        if (column < 0 || column >= Columns)
        { return Fail(MoveError.OutOfRange, board, turnMark); }

        if (playerMark != turnMark)
        { return Fail(MoveError.NotYourTurn, board, turnMark); }

        // шукаєм нижню вільну клітинку
        var row = Rows - 1;
        while (row >= 0 && board[row * Columns + column] != Empty) { row--; }

        if (row < 0)
        { return Fail(MoveError.CellTaken, board, turnMark); }

        var chars = board.ToCharArray();
        chars[row * Columns + column] = playerMark[0];
        var next = new string(chars);

        var (result, line) = Evaluate(next);
        var nextTurn = result == RoomResult.None
            ? (turnMark == TicTacToe.X ? TicTacToe.O : TicTacToe.X)
            : turnMark;

        return new MoveOutcome(MoveError.None, next, nextTurn, result, line);
    }

    private static MoveOutcome Fail(MoveError error, string board, string turnMark) =>
        new(error, board, turnMark, RoomResult.None, null);
}