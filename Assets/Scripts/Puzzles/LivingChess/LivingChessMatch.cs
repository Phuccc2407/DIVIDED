using System;
using System.Collections.Generic;
using Divided.Chess;

// Authoritative rules independent of Unity, visuals and networking.
public enum LivingChessResult { Playing, Won, ProtectedCaptured, Checkmated, Draw, WhiteFlag, BlackFlag, AttackDuelLost }

public sealed class LivingChessMatch
{
    public ChessPosition Position { get; private set; } = ChessPosition.Initial();
    public int ProtectedSquare { get; private set; } = 12; // White e2 pawn; identity survives promotion.
    public LivingChessResult Result { get; private set; }
    public readonly List<ChessMove> Moves = new List<ChessMove>();
    private readonly List<string> history = new List<string>();
    private string variantStart;
    private int variantMoveIndex;
    private readonly Dictionary<string, int> repetitions = new Dictionary<string, int>();
    public LivingChessMatch() { CountPosition(); }
    public string History => string.Join(" ", history);
    public string UciPosition
    {
        get
        {
            string start = variantStart ?? "position startpos";
            if (Moves.Count == variantMoveIndex) return start;
            return start + " moves " + string.Join(" ", Moves.GetRange(variantMoveIndex, Moves.Count - variantMoveIndex).ConvertAll(m => m.Uci));
        }
    }

    public bool TryFind(string uci, out ChessMove move)
    {
        foreach (var candidate in Position.LegalMoves())
            if (candidate.Uci == uci) { move = candidate; return true; }
        move = default; return false;
    }
    public static int CapturedSquare(ChessPosition before, ChessMove move)
    {
        if (before.Board[move.To] != '\0') return move.To;
        if (char.ToLowerInvariant(before.Board[move.From]) == 'p' && move.To == before.EnPassant)
            return move.To + (before.WhiteToMove ? -8 : 8);
        return -1;
    }
    public bool RequiresRhythm(ChessMove move)
    {
        int victim = CapturedSquare(Position, move);
        return victim >= 0 && (victim == ProtectedSquare || move.From == ProtectedSquare);
    }

    public void LoseAttackDuel()
    {
        if (Result == LivingChessResult.Playing) Result = LivingChessResult.AttackDuelLost;
    }

    public bool Play(string uci)
    {
        if (Result != LivingChessResult.Playing || !TryFind(uci, out var move)) return false;
        bool killed = CapturedSquare(Position, move) == ProtectedSquare;
        if (killed) ProtectedSquare = -1;
        else if (move.From == ProtectedSquare) ProtectedSquare = move.To;
        Position.Apply(move); Moves.Add(move); history.Add(uci);
        if (killed) Result = LivingChessResult.ProtectedCaptured;
        else CheckPosition();
        return true;
    }
    public bool Repel(string uci)
    {
        if (Result != LivingChessResult.Playing || Position.WhiteToMove || ProtectedSquare < 0
            || !TryFind(uci, out var attack) || CapturedSquare(Position, attack) != ProtectedSquare) return false;

        history.Add("!" + uci);
        char attacker = Position.Board[attack.From];
        Position.Board[attack.From] = '\0';
        if (attacker == 'k')
        {
            Result = LivingChessResult.Won;
            return true;
        }
        if (attacker == 'r' && attack.From == 56) Position.Castling &= ~8;
        if (attacker == 'r' && attack.From == 63) Position.Castling &= ~4;
        Position.EnPassant = -1;
        Position.Halfmove = 0;
        Position.Fullmove++;
        // Black still needs to answer its check if the attacker was its only proposed escape.
        Position.WhiteToMove = !Position.InCheck(false);
        variantStart = "position fen " + Position.Fen();
        variantMoveIndex = Moves.Count;
        CheckPosition();
        return true;
    }
    private void CheckPosition()
    {
        int repeated = CountPosition();
        var replies = Position.LegalMoves();
        if (replies.Count == 0)
            Result = Position.InCheck(Position.WhiteToMove)
                ? Position.WhiteToMove ? LivingChessResult.Checkmated : LivingChessResult.Won
                : LivingChessResult.Draw;
        else if (repeated >= 3 || Position.Halfmove >= 100 || Position.InsufficientMaterial())
            Result = LivingChessResult.Draw;
    }
    private int CountPosition()
    {
        string key = Position.RepetitionKey(); repetitions.TryGetValue(key, out int count);
        repetitions[key] = ++count; return count;
    }
    public void Flag(bool white)
    {
        if (Result == LivingChessResult.Playing) Result = white ? LivingChessResult.WhiteFlag : LivingChessResult.BlackFlag;
    }
    public static LivingChessMatch Replay(string history)
    {
        var match = new LivingChessMatch();
        foreach (string uci in (history ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            if (!(uci.StartsWith("!", StringComparison.Ordinal) ? match.Repel(uci.Substring(1)) : match.Play(uci))) throw new ArgumentException("Invalid chess history at " + uci);
        return match;
    }
}

public sealed class LivingChessClock
{
    public float White { get; private set; }
    public float Black { get; private set; }
    public LivingChessClock(float seconds) { White = Black = Math.Max(1, seconds); }
    // Called only by the server; selection and confirmation consume the same turn clock.
    public bool Tick(float delta, bool whiteTurn, bool paused)
    {
        if (!paused)
        {
            if (whiteTurn) White = Math.Max(0, White - Math.Max(0, delta));
            else Black = Math.Max(0, Black - Math.Max(0, delta));
        }
        return whiteTurn ? White <= 0 : Black <= 0;
    }
}
