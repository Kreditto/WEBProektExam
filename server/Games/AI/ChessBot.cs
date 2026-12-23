using Chess;
using ProjectG.Games;

namespace ProjectG.Games;

public static class ChessBot
{
    public const string Id = "bot";
    private const int Mate = 100_000;

    public static bool TryPlay(ChessGameState state, int depth = 2)
    {
        if (state.Status != ChessStatus.Active) return false;

        var board = ChessGame.BuildBoard(state);
        var turnId = board.Turn == PieceColor.White ? state.WhiteId : state.BlackId;
        if (turnId != Id) return false;

        Move? best = null;
        var bestScore = int.MinValue;

        //рандом щоб з рівних ходів вибирався випадковий
        foreach (var move in board.Moves(generateSan: false).OrderBy(_ => Random.Shared.Next()))
        {
            board.Move(move);
            var score = -Search(board, depth - 1);
            board.Cancel();

            if (score > bestScore) { bestScore = score; best = move; }
        }

        if (best is null) return false;

        char? promotion = best.Promotion is { } piece ? piece.Type.AsChar : null;
        return ChessGame.TryMove(state, Id,
            best.OriginalPosition.ToString(), best.NewPosition.ToString(), promotion, out _);
    }

    //пошук найкращого ходу
    private static int Search(ChessBoard board, int depth)
    {
        if (board.EndGame is { } end)
            return end.WonSide == null ? 0 : end.WonSide == board.Turn ? Mate : -Mate;

        if (depth <= 0) return Evaluate(board);

        var best = int.MinValue + 1;
        foreach (var move in board.Moves(generateSan: false))
        {
            board.Move(move);
            best = Math.Max(best, -Search(board, depth - 1));
            board.Cancel();
        }
        return best;
    }

    private static int Evaluate(ChessBoard board)
    {
        var score = 0;
        for (short x = 0; x < 8; x++)
            for (short y = 0; y < 8; y++)
            {
                var piece = board[x, y];
                if (piece is null) continue;

                var value = char.ToLower(piece.Type.AsChar) switch
                {
                    'p' => 100,
                    'n' => 320,
                    'b' => 330,
                    'r' => 500,
                    'q' => 900,
                    _ => 0
                };
                score += piece.Color == board.Turn ? value : -value;
            }
        return score;
    }
}