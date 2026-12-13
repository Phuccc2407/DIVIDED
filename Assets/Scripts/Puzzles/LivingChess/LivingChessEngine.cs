using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Divided.Chess;

// One process for the whole co-op match, idle between searches; never starts on clients.
public sealed class LivingChessEngine : IDisposable
{
    private Process process;
    private bool limitSupported;
    private int minElo, maxElo;
    public int ProcessStarts { get; private set; }
    public async Task<ComputerReply> ChooseAsync(ChessPosition position, string path, string uciPosition,
        int elo, int milliseconds, int depth, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string failure = "stockfish.exe not found at " + path;
        if (File.Exists(path))
        {
            try
            {
                if (process == null || process.HasExited) Start(path);
                Process current = process;
                using (cancellation.Register(() => Kill(current)))
                {
                    if (ProcessStarts > 0 && !initialized) await Initialize(current, cancellation);
                    bool limited = limitSupported && maxElo > 0;
                    int actualElo = Math.Max(minElo, Math.Min(maxElo, elo));
                    if (limited)
                    {
                        current.StandardInput.WriteLine("setoption name UCI_LimitStrength value true");
                        current.StandardInput.WriteLine("setoption name UCI_Elo value " + actualElo);
                    }
                    current.StandardInput.WriteLine("isready");
                    var deadline = Stopwatch.StartNew();
                    while (await ChessComputer.ReadLine(current, 5000, cancellation) != "readyok")
                        if (deadline.ElapsedMilliseconds > 5000) throw new TimeoutException("Engine readiness timed out.");
                    current.StandardInput.WriteLine(uciPosition);
                    current.StandardInput.WriteLine("go movetime " + milliseconds);
                    deadline.Restart();
                    while (deadline.ElapsedMilliseconds < milliseconds + 8000)
                    {
                        string line = await ChessComputer.ReadLine(current, milliseconds + 8000, cancellation);
                        if (!line.StartsWith("bestmove ", StringComparison.Ordinal)) continue;
                        string uci = line.Split(' ')[1];
                        foreach (var move in position.LegalMoves())
                            if (move.Uci == uci)
                                return new ComputerReply { Move = move, Engine = limited ? "Stockfish | target Elo " + actualElo + " (approx.)" : "Stockfish | strength limit unsupported" };
                        throw new IOException("Stockfish returned an illegal move.");
                    }
                    throw new TimeoutException("Stockfish search timed out.");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                cancellation.ThrowIfCancellationRequested();
                failure = ex.Message; Dispose();
            }
        }
        var fallback = await ChessComputer.ChooseAsync(position, "", uciPosition, elo, milliseconds, depth, cancellation);
        fallback.Engine += " | Stockfish unavailable: " + failure;
        return fallback;
    }
    private bool initialized;
    private void Start(string path)
    {
        Dispose(); initialized = false; minElo = maxElo = 0; limitSupported = false;
        process = new Process
        {
            StartInfo = new ProcessStartInfo(path)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(path)
            }
        };
        process.ErrorDataReceived += (sender, args) => { };
        process.Start(); process.BeginErrorReadLine(); process.StandardInput.AutoFlush = true; ProcessStarts++;
    }
    private async Task Initialize(Process current, CancellationToken cancellation)
    {
        current.StandardInput.WriteLine("uci"); var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < 5000)
        {
            string line = await ChessComputer.ReadLine(current, 5000, cancellation);
            if (line.StartsWith("option name UCI_LimitStrength ", StringComparison.Ordinal)) limitSupported = true;
            if (line.StartsWith("option name UCI_Elo ", StringComparison.Ordinal))
            {
                string[] parts = line.Split(' ');
                for (int i = 0; i + 1 < parts.Length; i++)
                {
                    if (parts[i] == "min") int.TryParse(parts[i + 1], out minElo);
                    if (parts[i] == "max") int.TryParse(parts[i + 1], out maxElo);
                }
            }
            if (line != "uciok") continue;
            current.StandardInput.WriteLine("setoption name Threads value 1");
            current.StandardInput.WriteLine("setoption name Hash value 16");
            current.StandardInput.WriteLine("setoption name Ponder value false");
            current.StandardInput.WriteLine("ucinewgame"); initialized = true; return;
        }
        throw new TimeoutException("Stockfish initialization timed out.");
    }
    private static void Kill(Process target)
    { try { if (!target.HasExited) target.Kill(); } catch { } }
    public void Dispose()
    {
        var old = process; process = null; initialized = false;
        if (old == null) return;
        Kill(old); old.Dispose();
    }
}
