using System;
using System.Collections.Generic;
using System.Text;

namespace Divided.Chess
{
    // Pure C#: a1 = 0, h8 = 63. Uppercase pieces are White.
    public struct ChessMove
    {
        public int From, To;
        public char Promotion;
        public ChessMove(int from, int to, char promotion = '\0')
        { From = from; To = to; Promotion = promotion; }
        public string Uci => Square(From) + Square(To) + (Promotion == '\0' ? "" : Promotion.ToString());
        public static string Square(int index) => "abcdefgh"[index % 8].ToString() + (index / 8 + 1);
    }

    public sealed class ChessPosition
    {
        public char[] Board = new char[64];
        public bool WhiteToMove = true;
        public int Castling = 15, EnPassant = -1, Halfmove, Fullmove = 1;
        public static bool IsWhite(char piece) => piece >= 'A' && piece <= 'Z';
        public static ChessPosition Initial()
        {
            var p = new ChessPosition();
            for (int i = 0; i < 8; i++)
            {
                p.Board[i] = "RNBQKBNR"[i]; p.Board[8 + i] = 'P';
                p.Board[48 + i] = 'p'; p.Board[56 + i] = "rnbqkbnr"[i];
            }
            return p;
        }
        public ChessPosition Copy()
        {
            var p = (ChessPosition)MemberwiseClone(); p.Board = (char[])Board.Clone(); return p;
        }
        public bool InCheck(bool white)
        {
            int king = Array.IndexOf(Board, white ? 'K' : 'k');
            return king < 0 || Attacked(king, !white);
        }
        public bool Attacked(int square, bool byWhite)
        {
            int x = square % 8, y = square / 8;
            for (int from = 0; from < 64; from++)
            {
                char piece = Board[from];
                if (piece == '\0' || IsWhite(piece) != byWhite) continue;
                int dx = x - from % 8, dy = y - from / 8;
                int ax = Math.Abs(dx), ay = Math.Abs(dy);
                char type = char.ToLowerInvariant(piece);
                if (type == 'p') { if (ax == 1 && dy == (byWhite ? 1 : -1)) return true; continue; }
                if (type == 'n') { if (ax * ay == 2) return true; continue; }
                if (type == 'k') { if (Math.Max(ax, ay) == 1) return true; continue; }
                bool diagonal = ax == ay && ax > 0;
                bool straight = (dx == 0 || dy == 0) && ax + ay > 0;
                if (!((type == 'b' && diagonal) || (type == 'r' && straight) || (type == 'q' && (diagonal || straight)))) continue;
                int sx = Math.Sign(dx), sy = Math.Sign(dy), cx = from % 8 + sx, cy = from / 8 + sy;
                bool clear = true;
                while (cx != x || cy != y)
                {
                    if (Board[cy * 8 + cx] != '\0') { clear = false; break; }
                    cx += sx; cy += sy;
                }
                if (clear) return true;
            }
            return false;
        }
        public List<ChessMove> LegalMoves()
        {
            var moves = new List<ChessMove>();
            for (int from = 0; from < 64; from++)
            {
                char piece = Board[from];
                if (piece == '\0' || IsWhite(piece) != WhiteToMove) continue;
                int x = from % 8, y = from / 8;
                char type = char.ToLowerInvariant(piece);
                if (type == 'p')
                {
                    int direction = WhiteToMove ? 1 : -1, ny = y + direction;
                    if (ny < 0 || ny > 7) continue;
                    int next = ny * 8 + x;
                    if (Board[next] == '\0')
                    {
                        AddPawn(moves, from, next);
                        if (y == (WhiteToMove ? 1 : 6) && Board[next + direction * 8] == '\0')
                            moves.Add(new ChessMove(from, next + direction * 8));
                    }
                    for (int dx = -1; dx <= 1; dx += 2)
                    {
                        int nx = x + dx;
                        if (nx < 0 || nx > 7) continue;
                        int target = ny * 8 + nx;
                        if ((Board[target] != '\0' && IsWhite(Board[target]) != WhiteToMove && char.ToLowerInvariant(Board[target]) != 'k')
                            || (target == EnPassant && Board[target] == '\0' && Board[target - direction * 8] == (WhiteToMove ? 'p' : 'P')))
                            AddPawn(moves, from, target);
                    }
                    continue;
                }
                if (type == 'k')
                {
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (dx != 0 || dy != 0) AddStep(moves, from, x + dx, y + dy);
                    int home = WhiteToMove ? 4 : 60, shift = WhiteToMove ? 0 : 2;
                    char rook = WhiteToMove ? 'R' : 'r';
                    if (from == home && !InCheck(WhiteToMove))
                    {
                        if ((Castling & (1 << shift)) != 0 && Board[home + 3] == rook
                            && Board[home + 1] == '\0' && Board[home + 2] == '\0'
                            && !Attacked(home + 1, !WhiteToMove) && !Attacked(home + 2, !WhiteToMove))
                            moves.Add(new ChessMove(from, home + 2));
                        if ((Castling & (2 << shift)) != 0 && Board[home - 4] == rook
                            && Board[home - 1] == '\0' && Board[home - 2] == '\0' && Board[home - 3] == '\0'
                            && !Attacked(home - 1, !WhiteToMove) && !Attacked(home - 2, !WhiteToMove))
                            moves.Add(new ChessMove(from, home - 2));
                    }
                    continue;
                }
                if (type == 'n')
                {
                    int[] dx = { 1, 2, 2, 1, -1, -2, -2, -1 };
                    int[] dy = { 2, 1, -1, -2, -2, -1, 1, 2 };
                    for (int i = 0; i < 8; i++) AddStep(moves, from, x + dx[i], y + dy[i]);
                    continue;
                }
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        if (type == 'b' && (dx == 0 || dy == 0)) continue;
                        if (type == 'r' && dx != 0 && dy != 0) continue;
                        int nx = x + dx, ny = y + dy;
                        while (nx >= 0 && nx < 8 && ny >= 0 && ny < 8)
                        {
                            int target = ny * 8 + nx;
                            AddStep(moves, from, nx, ny);
                            if (Board[target] != '\0') break;
                            nx += dx; ny += dy;
                        }
                    }
            }
            bool movingWhite = WhiteToMove;
            moves.RemoveAll(move => After(move).InCheck(movingWhite));
            return moves;
        }
        private void AddStep(List<ChessMove> moves, int from, int x, int y)
        {
            if (x < 0 || x > 7 || y < 0 || y > 7) return;
            char target = Board[y * 8 + x];
            if (target == '\0' || (IsWhite(target) != WhiteToMove && char.ToLowerInvariant(target) != 'k'))
                moves.Add(new ChessMove(from, y * 8 + x));
        }
        private static void AddPawn(List<ChessMove> moves, int from, int to)
        {
            if (to / 8 != 0 && to / 8 != 7) { moves.Add(new ChessMove(from, to)); return; }
            foreach (char piece in "qrbn") moves.Add(new ChessMove(from, to, piece));
        }
        public ChessPosition After(ChessMove move)
        {
            var p = Copy(); p.Apply(move); return p;
        }
        public void Apply(ChessMove move)
        {
            char piece = Board[move.From], captured = Board[move.To];
            bool pawn = char.ToLowerInvariant(piece) == 'p';
            if (pawn && move.To == EnPassant && captured == '\0')
                Board[move.To + (WhiteToMove ? -8 : 8)] = '\0';
            if (char.ToLowerInvariant(piece) == 'k')
            {
                Castling &= WhiteToMove ? ~3 : ~12;
                if (Math.Abs(move.To - move.From) == 2)
                {
                    int rookFrom = move.To > move.From ? move.From + 3 : move.From - 4;
                    int rookTo = move.To > move.From ? move.From + 1 : move.From - 1;
                    Board[rookTo] = Board[rookFrom]; Board[rookFrom] = '\0';
                }
            }
            ClearRookRight(move.From); ClearRookRight(move.To);
            Board[move.From] = '\0';
            Board[move.To] = move.Promotion == '\0' ? piece : (WhiteToMove ? char.ToUpperInvariant(move.Promotion) : move.Promotion);
            EnPassant = pawn && Math.Abs(move.To - move.From) == 16 ? (move.To + move.From) / 2 : -1;
            Halfmove = pawn || captured != '\0' ? 0 : Halfmove + 1;
            if (!WhiteToMove) Fullmove++;
            WhiteToMove = !WhiteToMove;
        }
        private void ClearRookRight(int square)
        {
            if (square == 0) Castling &= ~2;
            if (square == 7) Castling &= ~1;
            if (square == 56) Castling &= ~8;
            if (square == 63) Castling &= ~4;
        }
        public bool InsufficientMaterial()
        {
            int minor = 0, bishopColor = -1; bool bishopsOnly = true;
            for (int i = 0; i < 64; i++)
            {
                char p = char.ToLowerInvariant(Board[i]);
                if (p == '\0' || p == 'k') continue;
                if (p != 'b' && p != 'n') return false;
                minor++;
                if (p == 'n') bishopsOnly = false;
                else
                {
                    int color = (i % 8 + i / 8) % 2;
                    if (bishopColor == -1) bishopColor = color;
                    else if (bishopColor != color) bishopsOnly = false;
                }
            }
            return minor <= 1 || bishopsOnly;
        }
        public string Fen()
        {
            var b = new StringBuilder();
            for (int y = 7; y >= 0; y--)
            {
                int empty = 0;
                for (int x = 0; x < 8; x++)
                {
                    char piece = Board[y * 8 + x];
                    if (piece == '\0') { empty++; continue; }
                    if (empty > 0) { b.Append(empty); empty = 0; }
                    b.Append(piece);
                }
                if (empty > 0) b.Append(empty);
                if (y > 0) b.Append('/');
            }
            b.Append(WhiteToMove ? " w " : " b ");
            if (Castling == 0) b.Append('-');
            else for (int i = 0; i < 4; i++) if ((Castling & (1 << i)) != 0) b.Append("KQkq"[i]);
            b.Append(' ').Append(EnPassant < 0 ? "-" : ChessMove.Square(EnPassant));
            b.Append(' ').Append(Halfmove).Append(' ').Append(Fullmove);
            return b.ToString();
        }
        public string RepetitionKey()
        {
            // An en-passant square matters only when a legal capture exists.
            var p = Copy();
            if (p.EnPassant >= 0)
            {
                bool available = false;
                foreach (var m in LegalMoves())
                    if (m.To == EnPassant && char.ToLowerInvariant(Board[m.From]) == 'p') available = true;
                if (!available) p.EnPassant = -1;
            }
            string fen = p.Fen(); int last = fen.LastIndexOf(' ');
            return fen.Substring(0, fen.LastIndexOf(' ', last - 1));
        }
    }
}
