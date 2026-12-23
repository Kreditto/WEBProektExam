using Chess; // Serinus1.Chess

namespace ProjectG.Games;

public enum ChessStatus { Active, Finished }

public class ChessGameState
{
    public string WhiteId { get; set; } = "";
    public string BlackId { get; set; } = "";
    public List<string> Moves { get; set; } = new(); // "e2e4" 
    public ChessStatus Status { get; set; } = ChessStatus.Active;
    public string? WinnerId { get; set; }  
    public string? EndReason { get; set; } 
}



public static class ChessGame
{
    public static ChessGameState Create(string whiteId, string blackId) =>
        new() { WhiteId = whiteId, BlackId = blackId };

    public static ChessBoard BuildBoard(ChessGameState state)
    {
        var board = new ChessBoard { AutoEndgameRules = AutoEndgameRules.All };
        foreach (var uci in state.Moves)
        {
            if (!Apply(board, uci))
                throw new InvalidOperationException($"Пошкоджена історія партії: {uci}");
        }
        return board;
    }

    public static bool TryMove(ChessGameState state, string userId,
        string from, string to, char? promotion, out string? error)
    {
        error = null;
        if (state.Status != ChessStatus.Active) { error = "Партія вже закінчена"; return false; }

        var board = BuildBoard(state);
        var currentId = board.Turn == PieceColor.White ? state.WhiteId : state.BlackId;
        if (userId != currentId) { error = "Зараз не ваш хід"; return false; }

        var uci = $"{from}{to}{promotion}".ToLowerInvariant();
        try
        {
            if (!Apply(board, uci)) { error = "Неприпустимий хід"; return false; }
        }

        catch (ChessException) 
        {
            error = "Неприпустимий хід";
            return false;
        }

        // по замовченню перетворення на ферзь
        var last = board.ExecutedMoves[^1];
        if (last.IsPromotion && uci.Length == 4) uci += "q";

        state.Moves.Add(uci);

        if (board.EndGame is { } end)
        {
            state.Status = ChessStatus.Finished;
            state.EndReason = end.EndgameType.ToString();
            state.WinnerId =
                end.WonSide == null ? null :
                end.WonSide == PieceColor.White ? state.WhiteId : state.BlackId;
        }
        return true;
    }

    public static bool TryResign(ChessGameState state, string userId)
    {
        if (state.Status != ChessStatus.Active) return false;
        if (userId != state.WhiteId && userId != state.BlackId) return false;

        state.Status = ChessStatus.Finished;
        state.EndReason = "Resigned";
        state.WinnerId = userId == state.WhiteId ? state.BlackId : state.WhiteId;
        return true;
    }

    private static bool Apply(ChessBoard board, string uci)
    {
        if (uci.Length is not (4 or 5)) return false;

        var promotion = uci.Length == 5 ? uci[4] : 'q';
        if (!"qrbn".Contains(promotion)) return false;

        void OnPromote(object sender, PromotionEventArgs e) => e.PromotionResult = promotion switch
        {
            'r' => PromotionType.ToRook,
            'b' => PromotionType.ToBishop,
            'n' => PromotionType.ToKnight,
            _ => PromotionType.ToQueen
        };

        board.OnPromotePawn += OnPromote;
        try { return board.Move(new Move(uci[..2], uci[2..4])); }
        finally { board.OnPromotePawn -= OnPromote; }
    }
}