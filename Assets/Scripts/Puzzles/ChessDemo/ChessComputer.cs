using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Divided.Chess
{
    public sealed class ComputerReply
    {
        public ChessMove Move;
        public string Engine;
    }

    public static class ChessComputer
    {
        public static async Task<ComputerReply> ChooseAsync(ChessPosition position, string enginePath,
            string uciPosition, int elo, int milliseconds, int depth, CancellationToken cancellation)
        {
            string failure = null;
            if (File.Exists(enginePath))
            {
                try { return await Stockfish(position, enginePath, uciPosition, elo, milliseconds, cancellation); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { failure = "Stockfish unavailable: " + ex.Message; }
            }
            return await Task.Run(() =>
            {
                var search = new Search(cancellation, milliseconds);
                var move = search.Choose(position, depth);
                return new ComputerReply { Move = move, Engine = "Built-in C# AI (unrated)" + (failure == null ? "" : " | " + failure) };
            }, cancellation);
        }

        private static async Task<ComputerReply> Stockfish(ChessPosition position, string path,
            string uciPosition, int requestedElo, int milliseconds, CancellationToken cancellation)
        {
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(path)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(path)
                };
                process.ErrorDataReceived += (sender, args) => { }; // Drain stderr to avoid pipe deadlock.
                process.Start(); process.BeginErrorReadLine();
                using (cancellation.Register(() => { try { if (!process.HasExited) process.Kill(); } catch { } }))
                {
                    try
                    {
                        process.StandardInput.AutoFlush = true;
                        process.StandardInput.WriteLine("uci");
                        int minElo = 0, maxElo = 0; bool limitSupported = false;
                        while (true)
                        {
                            string line = await ReadLine(process, 5000, cancellation);
                            if (line.StartsWith("option name UCI_LimitStrength ", StringComparison.Ordinal)) limitSupported = true;
                            if (line.StartsWith("option name UCI_Elo ", StringComparison.Ordinal))
                            {
                                string[] tokens = line.Split(' ');
                                for (int i = 0; i + 1 < tokens.Length; i++)
                                {
                                    if (tokens[i] == "min") int.TryParse(tokens[i + 1], out minElo);
                                    if (tokens[i] == "max") int.TryParse(tokens[i + 1], out maxElo);
                                }
                            }
                            if (line == "uciok") break;
                        }
                        int elo = Math.Max(minElo, Math.Min(maxElo, requestedElo));
                        bool limited = limitSupported && maxElo > 0;
                        process.StandardInput.WriteLine("setoption name Threads value 1");
                        process.StandardInput.WriteLine("setoption name Hash value 16");
                        if (limited)
                        {
                            process.StandardInput.WriteLine("setoption name UCI_LimitStrength value true");
                            process.StandardInput.WriteLine("setoption name UCI_Elo value " + elo.ToString(CultureInfo.InvariantCulture));
                        }
                        process.StandardInput.WriteLine("isready");
                        while (await ReadLine(process, 5000, cancellation) != "readyok") { }
                        process.StandardInput.WriteLine("ucinewgame");
                        // Full move history preserves repetition information for the engine.
                        process.StandardInput.WriteLine(uciPosition);
                        process.StandardInput.WriteLine("go movetime " + milliseconds);
                        var deadline = Stopwatch.StartNew();
                        while (deadline.ElapsedMilliseconds < milliseconds + 8000)
                        {
                            string line = await ReadLine(process, milliseconds + 8000, cancellation);
                            if (!line.StartsWith("bestmove ", StringComparison.Ordinal)) continue;
                            string uci = line.Split(' ')[1];
                            foreach (var move in position.LegalMoves())
                                if (move.Uci == uci)
                                    return new ComputerReply { Move = move, Engine = limited ? "Stockfish | target Elo " + elo + " (approx.)" : "Stockfish | strength limit unsupported" };
                            throw new IOException("Engine returned an illegal move: " + uci);
                        }
                        throw new TimeoutException("Engine search timed out.");
                    }
                    finally
                    {
                        try
                        {
                            if (!process.HasExited)
                            {
                                process.StandardInput.WriteLine("quit");
                                if (!process.WaitForExit(150)) process.Kill();
                            }
                        }
                        catch { }
                    }
                }
            }
        }
        internal static async Task<string> ReadLine(Process process, int timeout, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            Task<string> read = process.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(timeout, cancellation)) != read)
            {
                cancellation.ThrowIfCancellationRequested();
                throw new TimeoutException("No response from Stockfish.");
            }
            cancellation.ThrowIfCancellationRequested();
            string line = await read;
            if (line == null) throw new IOException("Stockfish exited unexpectedly.");
            return line;
        }

        private sealed class Search
        {
            private readonly CancellationToken cancellation;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private readonly int milliseconds;
            private int nodes;
            public Search(CancellationToken token, int budget) { cancellation = token; milliseconds = budget; }
            private void CheckTime()
            {
                if ((++nodes & 127) != 0) return;
                cancellation.ThrowIfCancellationRequested();
                if (clock.ElapsedMilliseconds >= milliseconds) throw new TimeoutException();
            }
            public ChessMove Choose(ChessPosition position, int maxDepth)
            {
                var moves = position.LegalMoves();
                if (moves.Count == 0) throw new InvalidOperationException("No legal moves.");
                Order(position, moves);
                ChessMove best = moves[0];
                for (int depth = 1; depth <= maxDepth; depth++)
                {
                    int score = -1000000; ChessMove iterationBest = best;
                    try
                    {
                        foreach (var move in moves)
                        {
                            CheckTime();
                            int result = -Negamax(position.After(move), depth - 1, -1000000, -score, 1);
                            if (result > score) { score = result; iterationBest = move; }
                        }
                        best = iterationBest;
                        moves.RemoveAll(m => m.Uci == best.Uci); moves.Insert(0, best);
                    }
                    catch (TimeoutException) { break; }
                }
                cancellation.ThrowIfCancellationRequested();
                return best;
            }
            private int Negamax(ChessPosition position, int depth, int alpha, int beta, int ply)
            {
                CheckTime();
                var moves = position.LegalMoves();
                if (moves.Count == 0) return position.InCheck(position.WhiteToMove) ? -100000 + ply : 0;
                if (position.Halfmove >= 100 || position.InsufficientMaterial()) return 0;
                if (depth <= 0) return Quiescence(position, moves, alpha, beta, ply, 0);
                Order(position, moves);
                foreach (var move in moves)
                {
                    int score = -Negamax(position.After(move), depth - 1, -beta, -alpha, ply + 1);
                    if (score >= beta) return score;
                    if (score > alpha) alpha = score;
                }
                return alpha;
            }
            private int Quiescence(ChessPosition position, List<ChessMove> moves, int alpha, int beta, int ply, int extension)
            {
                CheckTime();
                bool check = position.InCheck(position.WhiteToMove);
                int evaluation = Evaluate(position);
                if (extension >= 6) return evaluation;
                if (!check)
                {
                    if (evaluation >= beta) return evaluation;
                    if (evaluation > alpha) alpha = evaluation;
                }
                Order(position, moves);
                foreach (var move in moves)
                {
                    if (!check && position.Board[move.To] == '\0' && move.Promotion == '\0' && move.To != position.EnPassant) continue;
                    var child = position.After(move);
                    var replies = child.LegalMoves();
                    int score = replies.Count == 0 ? (child.InCheck(child.WhiteToMove) ? 100000 - ply : 0)
                        : child.Halfmove >= 100 || child.InsufficientMaterial() ? 0
                        : -Quiescence(child, replies, -beta, -alpha, ply + 1, extension + 1);
                    if (score >= beta) return score;
                    if (score > alpha) alpha = score;
                }
                return alpha;
            }
            private static int Value(char piece)
            {
                switch (char.ToLowerInvariant(piece))
                {
                    case 'p': return 100; case 'n': return 320; case 'b': return 335;
                    case 'r': return 500; case 'q': return 900; case 'k': return 20000; default: return 0;
                }
            }
            private static void Order(ChessPosition p, List<ChessMove> moves)
            {
                moves.Sort((a, b) => Priority(p, b).CompareTo(Priority(p, a)));
            }
            private static int Priority(ChessPosition p, ChessMove m)
                => (p.Board[m.To] == '\0' ? 0 : 10 * Value(p.Board[m.To]) - Value(p.Board[m.From])) + Value(m.Promotion);
            private static int Evaluate(ChessPosition position)
            {
                int score = 0;
                for (int i = 0; i < 64; i++)
                {
                    char piece = position.Board[i]; if (piece == '\0') continue;
                    bool white = ChessPosition.IsWhite(piece);
                    int rank = white ? i / 8 : 7 - i / 8;
                    int center = 14 - Math.Abs(2 * (i % 8) - 7) - Math.Abs(2 * (i / 8) - 7);
                    int value = Value(piece);
                    switch (char.ToLowerInvariant(piece))
                    {
                        case 'p': value += rank * 8 + center * 2; break;
                        case 'n': value += center * 6; break;
                        case 'b': value += center * 3; break;
                        case 'k': value += rank < 2 && (i % 8 < 3 || i % 8 > 5) ? 30 : -center * 2; break;
                    }
                    score += white ? value : -value;
                }
                return position.WhiteToMove ? score : -score;
            }
        }
    }
}
