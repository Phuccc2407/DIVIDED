using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Divided.Chess;
using PurrNet;
using UnityEngine;

public enum LivingChessPhase { Inactive, Ready, Playing, Animating, Ended, RhythmDuel }

[Serializable]
public struct LivingChessArrowSprites
{
    public Sprite left, up, down, right;

    public Sprite ForDirection(char direction)
    {
        switch (direction)
        {
            case '0': return left;
            case '1': return up;
            case '2': return down;
            case '3': return right;
            default: return null;
        }
    }
}

public sealed class LivingChessPuzzleManager : PuzzleBase
{
    public static LivingChessPuzzleManager Instance { get; private set; }
    [Header("Scene and roles")]
    public int levelIndex;
    public LivingChessBoard smallBoard, largeBoard;
    public Transform operatorSpawn;
    public LevelSelectionManager levels;
    [Header("HUD typography")]
    public Font hudFont;
    [Tooltip("Status and puzzle instructions font size at 900px screen height. Can be changed during Play Mode.")]
    [Range(12, 60)] public int statusFontSize = 30;
    [Tooltip("Bottom-right key instructions font size at 900px screen height. Can be changed during Play Mode.")]
    [Range(12, 60)] public int controlsFontSize = 27;
    [Header("Hourglass model (optional)")]
    public GameObject hourglassModelPrefab;
    [Tooltip("Use existing scene models without changing their transform or creating duplicates.")]
    public Transform smallHourglassModel, largeHourglassModel;
    [Tooltip("Optional placement points in each room. Leave empty to use the board edge.")]
    public Transform smallHourglassAnchor, largeHourglassAnchor;
    public Vector3 hourglassModelOffset = Vector3.zero;
    public Vector3 hourglassModelRotation = Vector3.zero;
    public Vector3 hourglassModelScale = Vector3.one;
    public Vector3 hourglassTextOffset = new Vector3(0, 1.4f, 0);
    [Tooltip("One player can operate AND confirm for editor testing only.")]
    public bool allowSoloTest = true;
    [Header("Chess clock / engine")]
    [Range(1, 30)] public float minutesPerSide = 10;
    [Tooltip("Stockfish 19's lowest supported Elo is 1320.")]
    [Range(1320, 3190)] public int targetElo = 1700;
    [Range(200, 3000)] public int thinkMilliseconds = 1500;
    [Range(1, 6)] public int fallbackDepth = 4;
    [Header("Movement duration (both boards)")]
    [Min(.2f)] public float slideSeconds = 1.6f;
    [Min(.1f)] public float liftSeconds = .55f;
    [Min(.1f)] public float attackTravelSeconds = 1;
    [Min(.05f)] public float slamSeconds = .2f;
    [Min(.1f)] public float settleSeconds = .65f;
    [Header("Camera feedback")]
    [Range(0, 1)] public float shakeStrength = .18f;
    [Tooltip("Optional panoramic camera point for the giant-room player's capture scene.")]
    public Transform pawnCaptureCameraAnchor;
    public AudioClip lowTimeWarning;
    [Header("Rhythm duel")]
    [Tooltip("Scale these starting values by opponent piece and previous duel wins. Disable for fixed test settings.")]
    public bool scaleRhythmDifficulty = true;
    [Range(1, 20)] public int rhythmRounds = LivingChessRhythm.DefaultRounds;
    [Range(1, 16)] public int rhythmArrowsPerRound = LivingChessRhythm.DefaultArrowCount;
    [Range(1.7f, 30f)] public float rhythmRoundSeconds = LivingChessRhythm.DefaultRoundSeconds;
    [Tooltip("Allowed seconds before or after the Space marker.")]
    [Range(.04f, .5f)] public float rhythmTimingWindow = LivingChessRhythm.DefaultTimingWindow;
    [Header("Rhythm SFX")]
    public AudioClip rhythmStartSound;
    public AudioClip rhythmLeadIn;
    public AudioClip rhythmBeat;
    public AudioClip rhythmArrowCorrect;
    public AudioClip rhythmArrowWrong;
    public AudioClip rhythmHit;
    public AudioClip rhythmPerfect;
    public AudioClip rhythmMiss;
    public AudioClip rhythmWin;
    public AudioClip rhythmLose;
    public LivingChessArrowSprites defaultArrows;
    public LivingChessArrowSprites correctArrows;
    public LivingChessArrowSprites wrongArrows;

    public LivingChessPhase Phase { get; private set; }
    public LivingChessMatch Match { get; private set; } = new LivingChessMatch();
    public string Proposal { get; private set; } = "";
    public string Message { get; private set; } = "";
    public string EngineLabel { get; private set; } = "";
    public string OperatorOwner { get; private set; } = "";
    public string PawnOwner { get; private set; } = "";
    public int Revision { get; private set; }
    public int Session { get; private set; }
    public int ProposalId { get; private set; }
    public bool OperatorReady { get; private set; }
    public bool PawnReady { get; private set; }
    public float WhiteSeconds { get; private set; }
    public float BlackSeconds { get; private set; }
    public bool Active => Phase != LivingChessPhase.Inactive;
    private LivingChessClock clock;
    private float lastTick, nextClock, clockReceivedAt;
    private CancellationTokenSource engineCancellation;
    private LivingChessEngine engineSession;
    private Coroutine moveRoutine, endRoutine;
    private bool engineThinking, warnedWhite, warnedBlack, boardValid;
    private LivingChessPlayerView localView;
    private LivingChessRhythm rhythm;
    private int rhythmWins;
    private int[] rhythmRoundScores;
    private bool[] rhythmSubmitted;
    private float rhythmStartedAt;
    public bool CanSwapRooms => !solved && !Solo && !string.IsNullOrEmpty(PawnOwner)
        && (Phase == LivingChessPhase.Ready || Phase == LivingChessPhase.Playing);

    private void Awake()
    {
        Instance = this;
        if (levels == null) levels = LevelSelectionManager.Instance;
        boardValid = smallBoard != null && largeBoard != null && smallBoard.Initialize() && largeBoard.Initialize();
        if (!boardValid) Debug.LogError("Living Chess: board setup is incomplete. Check the 32 model positions.", this);
        localView = gameObject.AddComponent<LivingChessPlayerView>(); localView.Initialize(this);
    }
    protected override void OnSpawned()
    {
        base.OnSpawned();
        if (isServer) { Phase = LivingChessPhase.Inactive; Publish(); }
    }
    public void OnLevelEntered(int index)
    {
        if (!isServer) return;
        if (index != levelIndex)
        {
            if (Active) { StopMatch(); Phase = LivingChessPhase.Inactive; Proposal = ""; Publish(); }
            return;
        }
        if (Active) return;
        TryStartMatch();
    }

    private void TryStartMatch()
    {
        if (!boardValid || solved) return;
        var players = Players();
        if (players.Count < (SoloTestAllowed ? 1 : 2)) return;
        StopMatch();
        OperatorOwner = players[0].owner.ToString();
        PawnOwner = players.Count > 1 ? players[1].owner.ToString() : "";
        Match = new LivingChessMatch(); clock = new LivingChessClock(minutesPerSide * 60);
        WhiteSeconds = clock.White; BlackSeconds = clock.Black;
        Proposal = ""; Revision++; ProposalId++; Session++;
        warnedWhite = warnedBlack = false;
        rhythmWins = 0;
        EngineLabel = "Waiting for the first AI move";
        Phase = LivingChessPhase.Ready;
        Message = players.Count > 1 ? "Protect your partner on E2. Both players press Ready."
            : "SOLO TEST: operate the board and press E to confirm your own proposal.";
        OperatorReady = PawnReady = false;
        Publish(); PositionRoles();
    }
    public static List<PlayerController> Players()
    {
        var list = new List<PlayerController>(FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
        var owners = new HashSet<PlayerID>();
        list.RemoveAll(player => !player.isSpawned || !player.owner.HasValue || player.owner.Value.isServer
            || !owners.Add(player.owner.Value));
        list.Sort((a, b) => string.CompareOrdinal(a.owner.ToString(), b.owner.ToString())); return list;
    }
    public PlayerController FindPlayer(string ownerId)
    {
        if (string.IsNullOrEmpty(ownerId)) return null;
        foreach (var player in Players()) if (player.owner.ToString() == ownerId) return player;
        return null;
    }
    public bool IsOperator(PlayerController player) => player != null && player.owner.ToString() == OperatorOwner;
    public bool IsPawn(PlayerController player) => player != null && !string.IsNullOrEmpty(PawnOwner) && player.owner.ToString() == PawnOwner;
    private bool SoloTestAllowed => WaitForPlayersState.PlayerCountOr(allowSoloTest ? 1 : 2) == 1;
    public bool Solo => string.IsNullOrEmpty(PawnOwner) && SoloTestAllowed;
    private bool CallerIs(RPCInfo info, string role)
    {
        var player = FindPlayer(role);
        return player != null && player.owner == info.sender;
    }
    private bool ValidRequest(int session) => isServer && boardValid && !solved && Active && session == Session
        && levels != null && levels.CurrentLevelIndex == levelIndex;

    [ServerRpc(requireOwnership: false)]
    public void RequestReady(int session, RPCInfo info = default)
    {
        if (!ValidRequest(session) || Phase != LivingChessPhase.Ready) return;
        if (CallerIs(info, OperatorOwner) && !OperatorReady) OperatorReady = true;
        else if (CallerIs(info, PawnOwner) && !PawnReady) PawnReady = true;
        else return;
        if (OperatorReady && (PawnReady || Solo))
        {
            Phase = LivingChessPhase.Playing; lastTick = Time.unscaledTime;
            Message = "White to move. Choose a piece on the small board.";
        }
        else Message = OperatorReady ? "Operator ready. Waiting for your partner's E." : "Partner ready. Waiting for the operator.";
        Publish();
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestProposal(string uci, int revision, int session, RPCInfo info = default)
    {
        if (!ValidRequest(session) || !CallerIs(info, OperatorOwner)) return;
        ChargeClock();
        if (Phase != LivingChessPhase.Playing || !Match.Position.WhiteToMove || revision != Revision) return;
        if (string.IsNullOrEmpty(uci))
        { Proposal = ""; ProposalId++; Message = "Proposal cancelled. Choose another move."; Publish(); return; }
        if (!Match.TryFind(uci, out _)) return;
        Proposal = uci; ProposalId++;
        Message = "Partner: E to confirm, Q to reject. White's clock is running.";
        Publish();
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestConfirm(bool accept, int proposalId, int revision, int session, RPCInfo info = default)
    {
        if (!ValidRequest(session) || !(CallerIs(info, PawnOwner) || (Solo && CallerIs(info, OperatorOwner)))) return;
        ChargeClock();
        if (Phase != LivingChessPhase.Playing || !Match.Position.WhiteToMove || string.IsNullOrEmpty(Proposal)
            || proposalId != ProposalId || revision != Revision || !Match.TryFind(Proposal, out _)) return;
        string uci = Proposal; Proposal = ""; ProposalId++;
        if (!accept) { Message = "Partner rejected that move. Choose again."; Publish(); return; }
        moveRoutine = StartCoroutine(CommitMove(uci));
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestRestart(int session, RPCInfo info = default)
    {
        if (!ValidRequest(session) || Phase != LivingChessPhase.Ended || !CallerIs(info, OperatorOwner)) return;
        TryStartMatch();
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestHub(int session, RPCInfo info = default)
    {
        if (!ValidRequest(session) || !(CallerIs(info, OperatorOwner) || CallerIs(info, PawnOwner))) return;
        levels.ReturnPlayersToHub();
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestSwapRooms(int session, int revision, RPCInfo info = default)
    {
        if (!ValidRequest(session) || revision != Revision || !CanSwapRooms || !CallerIs(info, OperatorOwner)
            || FindPlayer(PawnOwner) == null) return;
        ChargeClock();
        if (!CanSwapRooms) return;
        string previousOperator = OperatorOwner;
        OperatorOwner = PawnOwner;
        PawnOwner = previousOperator;
        OperatorReady = PawnReady = false;
        Proposal = ""; ProposalId++; Revision++;
        Message = Phase == LivingChessPhase.Ready ? "Rooms swapped. Both players press Ready."
            : Match.Position.WhiteToMove ? "Rooms swapped. White to move." : "Rooms swapped. Black is thinking...";
        Publish();
    }

    [ServerRpc(requireOwnership: false)]
    public void SubmitRhythmRound(int session, int revision, int round, string keys, int elapsedMs, RPCInfo info = default)
    {
        if (!ValidRequest(session) || revision != Revision || Phase != LivingChessPhase.RhythmDuel || rhythm == null
            || !(CallerIs(info, PawnOwner) || (Solo && CallerIs(info, OperatorOwner)))) return;
        if (round < 0 || round >= rhythm.Patterns.Length || rhythmSubmitted[round]) return;
        float serverElapsed = Time.unscaledTime - rhythmStartedAt - round * rhythm.RoundSeconds;
        if (serverElapsed < 0 || serverElapsed >= rhythm.RoundSeconds + LivingChessRhythm.DeliveryGrace) return;
        rhythmSubmitted[round] = true;
        if (Mathf.Abs(serverElapsed - elapsedMs * .001f) <= LivingChessRhythm.DeliveryGrace)
            rhythmRoundScores[round] = rhythm.Score(round, keys, elapsedMs);
        if (!Solo) ShowRhythmRound(session, revision, round, rhythmRoundScores[round]);
    }

    [ObserversRpc(runLocally: true)]
    private void BeginRhythm(int session, int revision, int seed, int rounds, int arrowCount,
        float roundSeconds, float timingWindow, string rival, bool defense)
    {
        if (session == Session && revision == Revision && Phase == LivingChessPhase.RhythmDuel)
            localView.BeginRhythm(new LivingChessRhythm(seed, rounds, arrowCount, roundSeconds, timingWindow), rival, defense);
    }

    [ObserversRpc(runLocally: true)]
    private void ShowRhythmRound(int session, int revision, int round, int points)
    {
        if (session == Session && revision == Revision && Phase == LivingChessPhase.RhythmDuel)
            localView.ObserveRhythmRound(round, points);
    }

    [ObserversRpc(runLocally: true)]
    private void PlayRhythmResult(int session, int revision, bool won)
    {
        if (session == Session && revision == Revision && Phase == LivingChessPhase.RhythmDuel)
            localView.PlayRhythmSound(won ? rhythmWin : rhythmLose);
    }

    private void Update()
    {
        if (!isServer) return;
        if (levels == null) levels = LevelSelectionManager.Instance;
        if (!Active)
        {
            if (levels != null && levels.CurrentLevelIndex == levelIndex) TryStartMatch();
            return;
        }
        if (solved || levels == null || levels.CurrentLevelIndex != levelIndex)
        { OnLevelEntered(-1); return; }
        // A disconnected player must not leave the other player permanently frozen.
        if (Phase != LivingChessPhase.Ended && (FindPlayer(OperatorOwner) == null || (!string.IsNullOrEmpty(PawnOwner) && FindPlayer(PawnOwner) == null)))
        {
            StopMatch(); Phase = LivingChessPhase.Ended; Proposal = "";
            Message = "A player disconnected. Return to the hub."; Publish(); return;
        }
        ChargeClock();
        if (Phase == LivingChessPhase.Playing && !Match.Position.WhiteToMove && !engineThinking) StartEngineTurn();
        if (Time.unscaledTime >= nextClock)
        {
            nextClock = Time.unscaledTime + .25f;
            PublishClock(clock != null ? clock.White : 0, clock != null ? clock.Black : 0);
        }
    }
    private void ChargeClock()
    {
        float now = Time.unscaledTime, delta = Mathf.Max(0, now - lastTick); lastTick = now;
        if (Phase != LivingChessPhase.Playing || clock == null) return;
        if (clock.Tick(delta, Match.Position.WhiteToMove, false))
        {
            Match.Flag(Match.Position.WhiteToMove); FinishGame(); return;
        }
        if (clock.White <= 60 && !warnedWhite) { warnedWhite = true; WarnLowTime(); }
        if (clock.Black <= 60 && !warnedBlack) { warnedBlack = true; WarnLowTime(); }
    }
    private async void StartEngineTurn()
    {
        engineThinking = true;
        int session = Session;
        var cancellation = new CancellationTokenSource(); engineCancellation = cancellation;
        try
        {
            if (engineSession == null) engineSession = new LivingChessEngine();
            var reply = await engineSession.ChooseAsync(Match.Position.Copy(),
                Path.Combine(Application.streamingAssetsPath, "Stockfish", "stockfish.exe"), Match.UciPosition,
                targetElo, thinkMilliseconds, fallbackDepth, cancellation.Token);
            if (this == null || session != Session || Phase != LivingChessPhase.Playing || solved) return;
            ChargeClock();
            if (Phase != LivingChessPhase.Playing) return;
            if (!Match.TryFind(reply.Move.Uci, out _)) throw new InvalidOperationException("Illegal AI reply.");
            if (EngineLabel != reply.Engine)
            {
                EngineLabel = reply.Engine;
                string diagnostic = $"Living Chess: {EngineLabel}. AI move: {reply.Move.Uci}.";
                if (EngineLabel.StartsWith("Stockfish", StringComparison.Ordinal)) Debug.Log(diagnostic, this);
                else Debug.LogWarning(diagnostic, this);
            }
            engineThinking = false; engineCancellation = null; cancellation.Dispose();
            moveRoutine = StartCoroutine(CommitMove(reply.Move.Uci));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (this == null || session != Session) return;
            engineThinking = false; engineCancellation = null; cancellation.Dispose();
            Phase = LivingChessPhase.Ended; Message = "Engine error. Restart or return to the hub.";
            Debug.LogError("Living Chess: " + ex.Message, this); Publish();
        }
    }
    private IEnumerator CommitMove(string uci)
    {
        ChargeClock();
        if (Phase != LivingChessPhase.Playing || !Match.TryFind(uci, out var move)) yield break;
        var before = Match.Position.Copy(); string history = Match.History;
        int victim = LivingChessMatch.CapturedSquare(before, move);
        bool capture = victim >= 0;
        bool defense = victim >= 0 && victim == Match.ProtectedSquare;
        if (Match.RequiresRhythm(move))
        {
            char rival = before.Board[defense ? move.From : victim];
            string rivalName = LivingChessPlayerView.PieceName(rival);
            int seed = UnityEngine.Random.Range(0, int.MaxValue);
            int difficulty = scaleRhythmDifficulty ? LivingChessRhythm.Difficulty(rival, rhythmWins) : 0;
            rhythm = new LivingChessRhythm(seed, difficulty, rhythmRounds, rhythmArrowsPerRound,
                rhythmRoundSeconds, rhythmTimingWindow);
            rhythmSubmitted = new bool[rhythm.Patterns.Length];
            rhythmStartedAt = Time.unscaledTime;
            rhythmRoundScores = new int[rhythm.Patterns.Length];
            Phase = LivingChessPhase.RhythmDuel; Revision++;
            Message = defense ? "Defend against the " + rivalName + "!" : "Capture the " + rivalName + "!";
            Publish();
            BeginRhythm(Session, Revision, seed, rhythm.Patterns.Length, rhythm.Patterns[0].Length,
                rhythm.RoundSeconds, rhythm.TimingWindow, rivalName, defense);
            yield return new WaitForSecondsRealtime(rhythm.RoundSeconds * rhythm.Patterns.Length + LivingChessRhythm.DeliveryGrace);

            int rhythmScore = LivingChessRhythm.TotalScore(rhythmRoundScores);
            bool won = rhythmScore >= rhythm.Patterns.Length * LivingChessRhythm.PassingPointsPerRound;
            PlayRhythmResult(Session, Revision, won);
            rhythm = null;
            string score = " (" + rhythmScore + " points)";
            if (won) rhythmWins++;
            if (defense && won)
            {
                Phase = LivingChessPhase.Animating; Revision++;
                Message = "Defense won. The " + rivalName + " shatters" + score + ".";
                Publish();
                ShatterAttacker(move.From, Session, Revision);
                Match.Repel(uci);
                yield return new WaitForSecondsRealtime(settleSeconds + .5f);
                ResumeAfterMove(Message);
                yield break;
            }
            if (!defense && !won)
            {
                Match.LoseAttackDuel();
                ResumeAfterMove("Capture failed" + score + ". You lose. Restart the challenge.");
                yield break;
            }
            Message = (won ? "Capture won" : "Defense missed") + score + ".";
        }
        else Message = capture ? "Stone execution..." : "Pieces are moving...";
        Phase = LivingChessPhase.Animating; Revision++; Proposal = "";
        Publish(); // The snapshot still contains the pre-move position.
        BeginMotion(history, uci, Session, Revision);
        if (!Match.Play(uci)) yield break;
        float duration = capture ? liftSeconds + attackTravelSeconds + slamSeconds + settleSeconds : slideSeconds;
        yield return new WaitForSecondsRealtime(duration + .1f);
        ResumeAfterMove();
    }
    private void ResumeAfterMove(string feedback = null)
    {
        moveRoutine = null;
        if (Match.Result != LivingChessResult.Playing) { FinishGame(feedback); return; }
        Phase = LivingChessPhase.Playing; lastTick = Time.unscaledTime;
        string turn = Match.Position.InCheck(Match.Position.WhiteToMove) ? "CHECK! Find a legal escape."
            : Match.Position.WhiteToMove ? "White to move." : "Black is thinking...";
        Message = feedback == null ? turn : feedback + " " + turn;
        Publish();
    }
    private void FinishGame(string feedback = null)
    {
        CancelEngine(); Phase = LivingChessPhase.Ended; Proposal = ""; Revision++;
        switch (Match.Result)
        {
            case LivingChessResult.Won:
                Message = Array.IndexOf(Match.Position.Board, 'k') < 0
                    ? "The black king shattered. Your partner survived. YOU WIN!"
                    : "CHECKMATE. Your partner survived. YOU WIN!";
                break;
            case LivingChessResult.ProtectedCaptured: Message = "Your partner was captured. Restart the challenge."; break;
            case LivingChessResult.AttackDuelLost: Message = feedback ?? "Capture failed. You lose. Restart the challenge."; break;
            case LivingChessResult.Checkmated: Message = "White was checkmated. Restart the challenge."; break;
            case LivingChessResult.WhiteFlag: Message = "White ran out of time. Restart the challenge."; break;
            case LivingChessResult.BlackFlag: Message = "Black ran out of time. Your partner survived. YOU WIN!"; break;
            default: Message = "DRAW. Win with your partner alive to clear this room."; break;
        }
        Publish();
        if (Match.Result == LivingChessResult.Won || Match.Result == LivingChessResult.BlackFlag)
            endRoutine = StartCoroutine(WinAndReturn());
    }
    private IEnumerator WinAndReturn()
    {
        yield return new WaitForSecondsRealtime(2.5f);
        endRoutine = null; SolvePuzzle();
        if (levels != null) levels.ReturnPlayersToHub();
    }
    private void CancelEngine()
    {
        if (engineCancellation != null) { engineCancellation.Cancel(); engineCancellation.Dispose(); engineCancellation = null; }
        engineThinking = false;
    }
    private void StopMatch()
    {
        Session++; CancelEngine(); rhythm = null;
        if (engineSession != null) { engineSession.Dispose(); engineSession = null; }
        if (moveRoutine != null) { StopCoroutine(moveRoutine); moveRoutine = null; }
        if (endRoutine != null) { StopCoroutine(endRoutine); endRoutine = null; }
    }
    private void Publish()
    {
        if (clock != null) { WhiteSeconds = clock.White; BlackSeconds = clock.Black; }
        ReceiveState(Match.History, Proposal, (int)Phase, Revision, Session, ProposalId, Message, EngineLabel,
            OperatorOwner, PawnOwner, WhiteSeconds, BlackSeconds, (int)Match.Result, OperatorReady, PawnReady);
    }
    [ObserversRpc(runLocally: true, bufferLast: true)]
    private void ReceiveState(string history, string proposal, int phase, int revision, int session, int proposalId,
        string message, string engine, string operatorOwner, string pawnOwner, float white, float black, int result,
        bool operatorReady, bool pawnReady)
    {
        if (!isServer)
        {
            Match = LivingChessMatch.Replay(history);
            if (result == (int)LivingChessResult.AttackDuelLost) Match.LoseAttackDuel();
        }
        Phase = (LivingChessPhase)phase; Revision = revision; Session = session; ProposalId = proposalId;
        Proposal = proposal; Message = message; EngineLabel = engine; OperatorOwner = operatorOwner; PawnOwner = pawnOwner;
        OperatorReady = operatorReady; PawnReady = pawnReady;
        PublishClockLocal(white, black);
        if (!boardValid) return;
        smallBoard.Restore(history, FindPlayer(PawnOwner)); largeBoard.Restore(history, null);
        if (!string.IsNullOrEmpty(proposal) && Match.TryFind(proposal, out var move))
        { smallBoard.MarkProposal(move.From, move.To); largeBoard.MarkProposal(move.From, move.To); }
        else if (Phase != LivingChessPhase.Animating) { smallBoard.ClearMarks(); largeBoard.ClearMarks(); }
        if (Phase == LivingChessPhase.Inactive) localView.Release();
        localView.OnStateReceived(result == (int)LivingChessResult.ProtectedCaptured);
    }
    [ObserversRpc(runLocally: true)]
    private void BeginMotion(string history, string uci, int session, int revision)
    {
        if (!boardValid || session != Session || revision != Revision || Phase != LivingChessPhase.Animating) return;
        var before = LivingChessMatch.Replay(history);
        if (!before.TryFind(uci, out var move)) return;
        smallBoard.Restore(history, FindPlayer(PawnOwner)); largeBoard.Restore(history, null);
        smallBoard.Animate(before.Position, move, slideSeconds, liftSeconds, attackTravelSeconds, slamSeconds, settleSeconds);
        largeBoard.Animate(before.Position, move, slideSeconds, liftSeconds, attackTravelSeconds, slamSeconds, settleSeconds);
    }
    [ObserversRpc(runLocally: true)]
    private void ShatterAttacker(int square, int session, int revision)
    {
        if (!boardValid || session != Session || revision != Revision || Phase != LivingChessPhase.Animating) return;
        smallBoard.RemoveRepelledPiece(square, true);
        largeBoard.RemoveRepelledPiece(square, true);
    }
    [ObserversRpc(runLocally: true)]
    private void PositionRoles()
    {
        var op = FindPlayer(OperatorOwner);
        if (op != null && operatorSpawn != null) op.TeleportTo(operatorSpawn.position, operatorSpawn.rotation);
        var pawn = FindPlayer(PawnOwner);
        if (pawn != null && largeBoard != null) pawn.TeleportTo(largeBoard.Square(12) + largeBoard.Up * .04f, largeBoard.Facing);
    }
    [ObserversRpc(runLocally: true)]
    private void PublishClock(float white, float black) => PublishClockLocal(white, black);
    private void PublishClockLocal(float white, float black)
    { WhiteSeconds = white; BlackSeconds = black; clockReceivedAt = Time.unscaledTime; }
    public float DisplayTime(bool white)
    {
        float time = white ? WhiteSeconds : BlackSeconds;
        if (Phase == LivingChessPhase.Playing && Match.Position.WhiteToMove == white)
            time -= Mathf.Min(1, Mathf.Max(0, Time.unscaledTime - clockReceivedAt));
        return Mathf.Max(0, time);
    }
    [ObserversRpc(runLocally: true)]
    private void WarnLowTime()
    {
        if (lowTimeWarning != null && localView.LocalPlayer != null)
            AudioSource.PlayClipAtPoint(lowTimeWarning, localView.LocalPlayer.transform.position,
                SettingsManager.Instance != null ? SettingsManager.Instance.SfxVolume : 1);
    }
    protected override void OnDestroy()
    {
        StopMatch(); if (localView != null) localView.Release();
        if (Instance == this) Instance = null; base.OnDestroy();
    }
}
