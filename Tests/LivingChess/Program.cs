using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Divided.Chess;
class Program
{
    static int passed;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); passed++; Console.WriteLine("PASS " + label); }
    static long Perft(ChessPosition p, int depth) { if (depth == 0) return 1; long count=0; foreach(var m in p.LegalMoves()) count+=Perft(p.After(m),depth-1); return count; }
    static void Play(LivingChessMatch match, params string[] moves) { foreach(var m in moves) if(!match.Play(m))throw new Exception("illegal test move "+m); }
    static LivingChessMatch Custom(int protectedSquare, params (int square,char piece)[] pieces)
    {
        var match=new LivingChessMatch(); Array.Clear(match.Position.Board,0,64); match.Position.Castling=0;
        foreach(var piece in pieces) match.Position.Board[piece.square]=piece.piece;
        typeof(LivingChessMatch).GetProperty("ProtectedSquare").SetValue(match,protectedSquare); return match;
    }
    static async Task Main()
    {
        var initial=ChessPosition.Initial(); long[] counts={20,400,8902,197281};
        for(int d=1;d<=4;d++) Check(Perft(initial,d)==counts[d-1],"initial perft "+d);
        var match=new LivingChessMatch();Check(match.ProtectedSquare==12,"protected identity starts at E2");
        Play(match,"e2e4","d7d5","a2a3","d5e4");
        Check(match.Result==LivingChessResult.ProtectedCaptured&&match.ProtectedSquare==-1,"ordinary capture loses protected pawn");
        Check(!match.Play("a3a4"),"no moves accepted after loss");
        match=new LivingChessMatch();Play(match,"a2a3","d7d5","a3a4","d5d4","e2e4","d4e3");
        Check(match.Result==LivingChessResult.ProtectedCaptured&&match.Position.Board[28]=='\0',"en passant capture loses protected pawn");
        match=new LivingChessMatch();Play(match,"e2e4","d7d5","e4d5");
        Check(match.ProtectedSquare==35&&match.Result==LivingChessResult.Playing,"protected pawn tracks diagonal capture");
        var replay=LivingChessMatch.Replay(match.History);
        Check(replay.Position.Fen()==match.Position.Fen()&&replay.ProtectedSquare==35,"replay reconstructs board and identity");
        Check(replay.UciPosition=="position startpos moves e2e4 d7d5 e4d5","full UCI history");
        match=Custom(48,(4,'K'),(55,'k'),(48,'P'),(57,'r'));
        Play(match,"a7a8q");Check(match.ProtectedSquare==56&&match.Position.Board[56]=='Q',"promotion preserves identity");
        Play(match,"b8a8");Check(match.Result==LivingChessResult.ProtectedCaptured,"promoted representative still protected");
        match=Custom(8,(45,'K'),(46,'Q'),(8,'P'),(63,'k'));
        Play(match,"g6g7");Check(match.Result==LivingChessResult.Won&&match.ProtectedSquare==8,"checkmate wins with protected pawn alive");
        match=new LivingChessMatch();Play(match,"f2f3","e7e5","g2g4","d8h4");
        Check(match.Result==LivingChessResult.Checkmated,"normal checkmate loss");
        match=new LivingChessMatch();for(int n=0;n<2;n++)Play(match,"g1f3","g8f6","f3g1","f6g8");
        Check(match.Result==LivingChessResult.Draw,"threefold repetition draw");
        match = new LivingChessMatch();
        Play(match, "e2e4", "d7d5", "a2a3");
        Check(match.Repel("d5e4"), "winning defense repels the attacker");
        Check(match.ProtectedSquare == 28 && match.Position.Board[28] == 'P'
            && match.Position.Board[35] == '\0' && match.Position.WhiteToMove, "defense keeps the pawn and removes the black attacker");
        replay = LivingChessMatch.Replay(match.History);
        Check(replay.Position.Fen() == match.Position.Fen() && replay.UciPosition == "position fen " + match.Position.Fen(),
            "defense replays and gives the engine a valid FEN baseline");
        Play(match, "e4e5");
        Check(match.UciPosition.EndsWith(" moves e4e5"), "ordinary moves extend the post-defense engine position");
        match = new LivingChessMatch();
        Play(match, "a2a3", "d7d5", "a3a4", "d5d4", "e2e4");
        Check(match.Repel("d4e3") && match.Position.Board[28] == 'P' && match.Position.EnPassant == -1,
            "defending en passant preserves the protected pawn");
        match = Custom(28, (4, 'K'), (35, 'k'), (28, 'P'));
        match.Position.WhiteToMove = false;
        Check(match.Repel("d5e4") && match.Result == LivingChessResult.Won, "repelling a king ends the variant game");

        match = new LivingChessMatch();
        Play(match, "d2d4", "e7e5");
        Check(match.TryFind("d4e5", out var otherCapture) && !match.RequiresRhythm(otherCapture),
            "capture by a different white piece skips the duel");
        Check(match.TryFind("e2e4", out var normalMove) && !match.RequiresRhythm(normalMove),
            "ordinary move by the protected pawn skips the duel");
        var duelMatch = new LivingChessMatch();
        Play(duelMatch, "e2e4", "d7d5");
        Check(duelMatch.TryFind("e4d5", out var pawnCapture) && duelMatch.RequiresRhythm(pawnCapture),
            "the protected pawn starts a duel when capturing after leaving e2");
        Play(duelMatch, "a2a3");
        Check(duelMatch.TryFind("d5e4", out var pawnThreat) && duelMatch.RequiresRhythm(pawnThreat),
            "the protected pawn starts a duel when threatened after leaving e2");
        string beforeLoss = match.History;
        match.LoseAttackDuel();
        Check(match.Result == LivingChessResult.AttackDuelLost && match.History == beforeLoss && !match.Play("d4e5"),
            "losing an attack duel ends the game without applying the capture");

        var pawnRhythm = new LivingChessRhythm(42, LivingChessRhythm.Difficulty('p', 0));
        var knightRhythm = new LivingChessRhythm(42, LivingChessRhythm.Difficulty('n', 0));
        var rookRhythm = new LivingChessRhythm(42, LivingChessRhythm.Difficulty('r', 0));
        var queenRhythm = new LivingChessRhythm(42, LivingChessRhythm.Difficulty('q', 0));
        Check(pawnRhythm.Patterns.Length == 5 && knightRhythm.Patterns.Length == 6 && queenRhythm.Patterns.Length == 7,
            "duel length increases with piece rank");
        Check(rookRhythm.Patterns[0].Length > knightRhythm.Patterns[0].Length && rookRhythm.TimingWindow < knightRhythm.TimingWindow && rookRhythm.RoundSeconds < knightRhythm.RoundSeconds
            && LivingChessRhythm.Difficulty('p', 2) > LivingChessRhythm.Difficulty('p', 0), "piece rank and prior wins increase difficulty");
        var customRhythm = new LivingChessRhythm(42, 0, 2, 4, 2.5f, .2f);
        var observerRhythm = new LivingChessRhythm(42, customRhythm.Patterns.Length, customRhythm.Patterns[0].Length,
            customRhythm.RoundSeconds, customRhythm.TimingWindow);
        Check(customRhythm.Patterns.Length == 2 && customRhythm.Patterns[0].Length == 4
            && customRhythm.RoundSeconds == 2.5f && customRhythm.TimingWindow == .2f
            && observerRhythm.Patterns.SequenceEqual(customRhythm.Patterns),
            "manual settings govern the duel and reproduce it for observers");
        string keys = pawnRhythm.Patterns[0];
        int beat = pawnRhythm.MillisecondsUntilBeat;
        Check(pawnRhythm.Score(0, keys, beat) == 100 && pawnRhythm.Score(0, keys, beat + 150) == 75
            && pawnRhythm.Score(0, keys, beat - 300) == 35, "timing grades equally before and after the beat");
        Check(pawnRhythm.Score(0, "", beat) == 0 && pawnRhythm.Score(0, keys, beat + 500) == 0
            && pawnRhythm.Score(pawnRhythm.Patterns.Length, keys, beat) == 0, "incorrect, late, and out-of-range rounds score zero");
        Check(LivingChessRhythm.TotalScore(new[] { 100, 100, 75, 100, 100 }) == 495,
            "consecutive perfect hits add combo points and Great resets the streak");
        var timer=new LivingChessClock(600);timer.Tick(60,true,false);Check(timer.White==540&&timer.Black==600,"white turn clock");
        timer.Tick(200,true,true);Check(timer.White==540,"animation pauses clock");
        timer.Tick(70,false,false);Check(timer.Black==530,"black turn clock");
        Check(timer.Tick(600,true,false)&&timer.White==0,"timeout clamps at zero");
        match=new LivingChessMatch();match.Flag(true);Check(match.Result==LivingChessResult.WhiteFlag,"white timeout result");
        match=new LivingChessMatch();match.Flag(false);Check(match.Result==LivingChessResult.BlackFlag,"black timeout result");
        bool bad=false;try{LivingChessMatch.Replay("e2e5");}catch(ArgumentException){bad=true;}Check(bad,"invalid history rejected");
        var reply=await ChessComputer.ChooseAsync(initial,"missing.exe","position startpos",1500,250,3,CancellationToken.None);
        Check(initial.LegalMoves().Any(m=>m.Uci==reply.Move.Uci),"fallback AI returns legal move");
        string stockfish=System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(),"Assets","StreamingAssets","Stockfish","stockfish.exe");
        if (System.IO.File.Exists(stockfish)) {
        reply=await ChessComputer.ChooseAsync(initial,stockfish,"position startpos",1000,250,3,CancellationToken.None);
        Check(reply.Engine.StartsWith("Stockfish"),"real Stockfish process and UCI handshake");
        Check(initial.LegalMoves().Any(m=>m.Uci==reply.Move.Uci),"real Stockfish returns legal move");
        Console.WriteLine("ENGINE "+reply.Engine);
        var defended = new LivingChessMatch();
        Play(defended, "e2e4", "d7d5", "a2a3");
        defended.Repel("d5e4");
        reply = await ChessComputer.ChooseAsync(defended.Position, stockfish, defended.UciPosition, 1320, 200, 3, CancellationToken.None);
        Check(reply.Engine.StartsWith("Stockfish") && defended.TryFind(reply.Move.Uci, out _),
            "Stockfish can play after the attacker shatters");
        using (var session=new LivingChessEngine())
        {
            match=new LivingChessMatch();Play(match,"e2e4");
            reply=await session.ChooseAsync(match.Position,stockfish,match.UciPosition,1500,200,3,CancellationToken.None);
            Check(reply.Engine.StartsWith("Stockfish") && match.Play(reply.Move.Uci),"persistent Stockfish engine first legal reply");
            var whiteMove=match.Position.LegalMoves()[0];Check(match.Play(whiteMove.Uci),"legal white reply");
            reply=await session.ChooseAsync(match.Position,stockfish,match.UciPosition,1500,200,3,CancellationToken.None);
            Check(reply.Engine.StartsWith("Stockfish") && match.Play(reply.Move.Uci) && session.ProcessStarts==1,"two searches reuse one Stockfish process");
        }
        }
        var cancel=new CancellationTokenSource();cancel.Cancel();bool cancelled=false;
        try{await ChessComputer.ChooseAsync(initial,stockfish,"position startpos",1500,1000,4,cancel.Token);}catch(OperationCanceledException){cancelled=true;}
        Check(cancelled,"engine cancellation");
        Console.WriteLine("TOTAL "+passed+" passed");
    }
}
