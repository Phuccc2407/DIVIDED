using System.Collections.Generic;
using Divided.Chess;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class LivingChessPlayerView : MonoBehaviour
{
    private static LivingChessPlayerView activeView;
    private static int closedFrame = -1;
    public static bool ConsumesInput => (activeView != null && activeView.boardOpen) || closedFrame == Time.frameCount;
    public PlayerController LocalPlayer { get; private set; }
    public bool BoardOpen => boardOpen;
    private LivingChessPuzzleManager puzzle;
    private bool boardOpen, previousBlock, previousVisible, captured;
    private int boardOpenedFrame = -1;
    private CursorLockMode previousCursor;
    private Camera cameraView;
    private Vector3 savedCameraPosition, shakeOffset;
    private Quaternion savedCameraRotation;
    private float savedFov, shakeTime, shakeAmount;
    private bool deathOverview, deathImpact;
    private int deathSession;
    private Vector3 pawnCameraPosition;
    private Quaternion pawnCameraRotation;
    private float pawnCameraFov;
    private readonly List<Renderer> deathRenderers = new List<Renderer>();
    private readonly List<UnityEngine.Rendering.ShadowCastingMode> deathShadows = new List<UnityEngine.Rendering.ShadowCastingMode>();
    private readonly List<bool> deathEnabled = new List<bool>();
    private Vector3 overviewPosition;
    private Quaternion overviewRotation;
    private float overviewFov = 62;
    private void BeginDeathOverview()
    {
        FindLocalPlayer();
        if (deathOverview || !puzzle.Active || LocalPlayer == null || !puzzle.IsPawn(LocalPlayer) || LocalPlayer.ViewCamera == null) return;
        var camera = LocalPlayer.ViewCamera;
        camera.transform.localPosition -= shakeOffset; shakeOffset = Vector3.zero;
        pawnCameraPosition = camera.transform.localPosition; pawnCameraRotation = camera.transform.localRotation; pawnCameraFov = camera.fieldOfView;
        deathOverview = true; deathImpact = false; deathSession = puzzle.Session;
        foreach (var renderer in LocalPlayer.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer)) continue;
            if (renderer.GetComponent<TMPro.TMP_Text>() != null) continue;
            deathRenderers.Add(renderer); deathShadows.Add(renderer.shadowCastingMode); deathEnabled.Add(renderer.enabled);
            if (renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        var board = puzzle.largeBoard;
        float aspect = Mathf.Max(.4f, camera.aspect), fov = 62;
        float halfHeight = board.CellSize * 6.1f;
        float distance = halfHeight / (Mathf.Tan(fov * Mathf.Deg2Rad * .5f) * Mathf.Min(1, aspect));
        Vector3 direction = (board.Up * 1.5f - board.Forward).normalized;
        overviewPosition = board.Center + direction * distance;
        overviewRotation = Quaternion.LookRotation(board.Center - overviewPosition, board.Up);
        if (puzzle.pawnCaptureCameraAnchor != null)
        {
            overviewPosition = puzzle.pawnCaptureCameraAnchor.position;
            overviewRotation = puzzle.pawnCaptureCameraAnchor.rotation;
        }
        else
        {
            // Keep the viewpoint inside walls/ceiling rather than pulling it through the room shell.
            Vector3 origin = board.Center + board.Up * board.CellSize * .6f;
            Vector3 delta = overviewPosition - origin;
            if (Physics.SphereCast(origin, board.CellSize * .06f, delta.normalized, out var hit, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                overviewPosition = origin + delta.normalized * Mathf.Max(board.CellSize, hit.distance - board.CellSize * .12f);
                overviewRotation = Quaternion.LookRotation(board.Center - overviewPosition, board.Up);
                float available = Vector3.Distance(board.Center, overviewPosition);
                fov = Mathf.Clamp(2 * Mathf.Atan(halfHeight / (available * Mathf.Min(1, aspect))) * Mathf.Rad2Deg, 62, 125);
            }
        }
        overviewFov = fov;
        camera.transform.SetPositionAndRotation(overviewPosition, overviewRotation); camera.fieldOfView = overviewFov;
        LocalPlayer.SetChessControl(true, true);
    }
    private void EndDeathOverview()
    {
        if (!deathOverview) return;
        if (LocalPlayer != null && LocalPlayer.ViewCamera != null)
        {
            var camera = LocalPlayer.ViewCamera;
            camera.transform.localPosition = pawnCameraPosition; camera.transform.localRotation = pawnCameraRotation; camera.fieldOfView = pawnCameraFov;
        }
        for (int i = 0; i < deathRenderers.Count; i++)
            if (deathRenderers[i] != null) { deathRenderers[i].enabled = deathEnabled[i]; deathRenderers[i].shadowCastingMode = deathShadows[i]; }
        deathRenderers.Clear(); deathShadows.Clear(); deathEnabled.Clear();
        deathOverview = deathImpact = false; shakeOffset = Vector3.zero; shakeTime = 0;
    }
    private int selected = -1, promotionFrom = -1, promotionTo = -1;
    private int positionedSession = -1;
    private bool positionedAsPawn;
    private LivingChessRhythm rhythm;
    private bool watchingRhythm;
    private AudioSource rhythmAudio;
    private float rhythmStart;
    private int rhythmRound, displayedRound, localScore, submittedRound, perfectStreak;
    private int[] rhythmRoundScores;
    private string enteredKeys, grade, rhythmTitle;
    private int lastBeat;
    private int wrongArrowIndex;
    private float wrongArrowUntil;
    private AudioClip defaultBeat;
    private GUIStyle statusStyle, controlsStyle, rhythmStyle;
    private UnityEngine.Rendering.Volume glowVolume;
    private UnityEngine.Rendering.VolumeProfile glowProfile;
    private UnityEngine.Rendering.Universal.Bloom glowBloom;
    public void Initialize(LivingChessPuzzleManager manager)
    {
        puzzle = manager;
        var glow = new GameObject("Chess marker bloom"); glow.transform.SetParent(transform, false);
        glowVolume = glow.AddComponent<UnityEngine.Rendering.Volume>();
        glowVolume.isGlobal = true; glowVolume.priority = 100; glowVolume.weight = 0;
        glowProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
        glowBloom = glowProfile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
        glowBloom.intensity.Override(.4f); glowBloom.threshold.Override(1f); glowBloom.scatter.Override(.55f);
        glowVolume.sharedProfile = glowProfile;
        if (puzzle.largeBoard != null)
        { puzzle.largeBoard.Impact += OnImpact; puzzle.largeBoard.ProtectedCaptureThreat += OnCaptureThreat; }
        BuildTable(); BuildHourglasses();
    }
    private void BuildTable()
    {
        if (puzzle.smallBoard == null || puzzle.smallBoard.grid == null) return;
        var table = new GameObject("Chess table - E to use");
        table.transform.SetParent(puzzle.smallBoard.transform, true);
        table.transform.SetPositionAndRotation(puzzle.smallBoard.Center, puzzle.smallBoard.Facing);
        int layer = LayerMask.NameToLayer("Interactable"); table.layer = layer >= 0 ? layer : 0;
        LivingChessBoard.SetWorldScale(table.transform, Vector3.one);
        var collider = table.AddComponent<BoxCollider>(); collider.size = new Vector3(puzzle.smallBoard.CellSize * 8.2f, .12f, puzzle.smallBoard.CellSize * 8.2f);
        table.AddComponent<LivingChessTable>().Initialize(puzzle);
    }
    private void BuildHourglasses()
    {
        foreach (var board in new[] { puzzle.smallBoard, puzzle.largeBoard })
        {
            if (board == null || board.grid == null) continue;
            var obj = new GameObject(board.giant ? "Giant hourglass" : "Small hourglass");
            var sceneModel = board == puzzle.largeBoard ? puzzle.largeHourglassModel : puzzle.smallHourglassModel;
            if (sceneModel != null)
            {
                obj.transform.SetParent(board.transform, true);
                LivingChessBoard.SetWorldScale(obj.transform, Vector3.one);
                obj.AddComponent<LivingChessHourglass>().Initialize(puzzle, board, sceneModel);
                continue;
            }
            obj.transform.SetParent(board.transform, true);
            obj.transform.SetPositionAndRotation(board.Center + board.grid.TransformVector(board.fileStep) * 3.6f, board.Facing);
            LivingChessBoard.SetWorldScale(obj.transform, Vector3.one * board.CellSize * 1.5f);
            var anchor = board == puzzle.largeBoard ? puzzle.largeHourglassAnchor : puzzle.smallHourglassAnchor;
            if (anchor != null)
            {
                obj.transform.SetParent(anchor, false);
                obj.transform.localPosition = Vector3.zero;
                obj.transform.localRotation = Quaternion.identity;
                obj.transform.localScale = Vector3.one;
            }
            obj.AddComponent<LivingChessHourglass>().Initialize(puzzle, board);
        }
    }
    private void FindLocalPlayer()
    {
        if (LocalPlayer != null && LocalPlayer.isOwner) return;
        LocalPlayer = null;
        foreach (var player in LivingChessPuzzleManager.Players())
            if (player.isOwner) { LocalPlayer = player; break; }
    }
    public void OpenBoard()
    {
        FindLocalPlayer();
        if (boardOpen || puzzle == null || !puzzle.Active || !puzzle.IsOperator(LocalPlayer) || PlayerInputBlocker.IsBlocked) return;
        cameraView = LocalPlayer.ViewCamera; if (cameraView == null) return;
        previousBlock = PlayerInputBlocker.IsBlocked; previousCursor = Cursor.lockState; previousVisible = Cursor.visible;
        savedCameraPosition = cameraView.transform.localPosition; savedCameraRotation = cameraView.transform.localRotation; savedFov = cameraView.fieldOfView;
        activeView = this; boardOpen = true;
        boardOpenedFrame = Time.frameCount;
        PlayerInputBlocker.SetBlocked(true); LocalPlayer.SetChessControl(true, true);
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    public void CloseBoard()
    {
        if (!boardOpen) return;
        boardOpen = false; closedFrame = Time.frameCount;
        if (cameraView != null)
        {
            cameraView.transform.localPosition = savedCameraPosition;
            cameraView.transform.localRotation = savedCameraRotation; cameraView.fieldOfView = savedFov;
        }
        PlayerInputBlocker.SetBlocked(previousBlock);
        Cursor.lockState = previousCursor; Cursor.visible = previousVisible;
        if (LocalPlayer != null) LocalPlayer.SetChessControl(false, false);
        selected = promotionFrom = promotionTo = -1;
    }
    public void Release()
    {
        if (glowVolume != null) glowVolume.weight = 0;
        EndDeathOverview();
        CloseBoard();
        if (LocalPlayer != null)
        {
            LocalPlayer.SetChessControl(false, false);
            if (LocalPlayer.ViewCamera != null) LocalPlayer.ViewCamera.transform.localPosition -= shakeOffset;
        }
        shakeOffset = Vector3.zero; shakeTime = 0; captured = false; rhythm = null;
    }
    internal void BeginRhythm(LivingChessRhythm challenge, string rival, bool defense)
    {
        FindLocalPlayer();
        if (!puzzle.IsPawn(LocalPlayer) && !puzzle.IsOperator(LocalPlayer)) return;
        watchingRhythm = !puzzle.Solo && puzzle.IsOperator(LocalPlayer);
        if (!watchingRhythm) LocalPlayer.SetChessControl(true, true);
        PlayRhythmSound(puzzle.rhythmStartSound);
        rhythm = challenge;
        rhythmStart = Time.unscaledTime;
        rhythmRound = displayedRound = -1;
        submittedRound = wrongArrowIndex = -1;
        localScore = perfectStreak = 0;
        rhythmRoundScores = new int[rhythm.Patterns.Length];
        enteredKeys = grade = "";
        rhythmTitle = (defense ? "DEFEND AGAINST " : "CAPTURE ") + rival.ToUpperInvariant();
    }

    internal void ObserveRhythmRound(int round, int points)
    {
        if (rhythm == null || !watchingRhythm || round < 0 || round >= rhythmRoundScores.Length) return;
        rhythmRoundScores[round] = points;
        localScore = LivingChessRhythm.TotalScore(rhythmRoundScores);
        if (round < submittedRound) return;
        submittedRound = round;
        grade = LivingChessRhythm.Grade(points);
    }

    private void UpdateRhythm(Keyboard keyboard)
    {
        float elapsed = Time.unscaledTime - rhythmStart;
        rhythmRound = Mathf.FloorToInt(elapsed / rhythm.RoundSeconds);
        if (watchingRhythm)
        {
            if (boardOpen && keyboard != null && keyboard.escapeKey.wasPressedThisFrame) CloseBoard();
            return;
        }
        if (displayedRound != rhythmRound)
        {
            if (displayedRound >= 0 && submittedRound != displayedRound)
            {
                grade = "MISS";
                perfectStreak = 0;
                PlayRhythmSound(puzzle.rhythmMiss);
            }
            displayedRound = rhythmRound;
            enteredKeys = "";
            wrongArrowIndex = -1;
            lastBeat = -1;
        }
        if (rhythmRound >= rhythm.Patterns.Length) return;
        float roundTime = elapsed - rhythmRound * rhythm.RoundSeconds;
        const float beatInterval = .55f;
        float cueStart = rhythm.BeatSeconds - beatInterval * 2;
        int beatIndex = Mathf.Clamp(Mathf.FloorToInt((roundTime - cueStart) / beatInterval + .0001f), -1, 2);
        if (beatIndex > lastBeat)
        {
            lastBeat = beatIndex;
            PlayBeat(beatIndex == 2);
        }
        if (submittedRound == rhythmRound || keyboard == null || (PlayerInputBlocker.IsBlocked && !boardOpen)) return;
        var pattern = rhythm.Patterns[rhythmRound];
        int arrowCount = (keyboard.leftArrowKey.wasPressedThisFrame ? 1 : 0) + (keyboard.upArrowKey.wasPressedThisFrame ? 1 : 0)
            + (keyboard.downArrowKey.wasPressedThisFrame ? 1 : 0) + (keyboard.rightArrowKey.wasPressedThisFrame ? 1 : 0);
        if (arrowCount > 0)
        {
            char key = keyboard.leftArrowKey.wasPressedThisFrame ? '0' : keyboard.upArrowKey.wasPressedThisFrame ? '1'
                : keyboard.downArrowKey.wasPressedThisFrame ? '2' : '3';
            int index = enteredKeys.Length;
            if (arrowCount == 1 && index < pattern.Length && key == pattern[index])
            {
                enteredKeys += key;
                PlayRhythmSound(puzzle.rhythmArrowCorrect);
                if (wrongArrowIndex == index) wrongArrowIndex = -1;
            }
            else
            {
                PlayRhythmSound(puzzle.rhythmArrowWrong);
                wrongArrowIndex = Mathf.Min(index, pattern.Length - 1);
                wrongArrowUntil = Time.unscaledTime + .35f;
                enteredKeys = arrowCount == 1 && index < pattern.Length && key == pattern[0] ? key.ToString() : "";
            }
        }
        if (!keyboard.spaceKey.wasPressedThisFrame) return;
        int milliseconds = Mathf.RoundToInt(roundTime * 1000);
        int points = rhythm.Score(rhythmRound, enteredKeys, milliseconds);
        PlayRhythmSound(points == 0 ? puzzle.rhythmMiss : points == 100 && puzzle.rhythmPerfect != null ? puzzle.rhythmPerfect : puzzle.rhythmHit);
        rhythmRoundScores[rhythmRound] = points;
        int total = LivingChessRhythm.TotalScore(rhythmRoundScores);
        perfectStreak = points == 100 ? perfectStreak + 1 : 0;
        string combo = perfectStreak > 1 ? " x" + perfectStreak : "";
        grade = LivingChessRhythm.Grade(points) + combo + "   +" + (total - localScore);
        localScore = total;
        submittedRound = rhythmRound;
        puzzle.SubmitRhythmRound(puzzle.Session, puzzle.Revision, rhythmRound, enteredKeys, milliseconds);
    }

    private void PlayBeat(bool target)
    {
        AudioClip clip = !target && puzzle.rhythmLeadIn != null ? puzzle.rhythmLeadIn : puzzle.rhythmBeat;
        if (clip == null && defaultBeat == null)
        {
            const int rate = 22050;
            var samples = new float[1323];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Sin(i * 2 * Mathf.PI * 880 / rate) * (1f - i / (float)samples.Length) * .35f;
            defaultBeat = AudioClip.Create("Chess rhythm cue", samples.Length, 1, rate, false);
            defaultBeat.SetData(samples, 0);
        }
        PlayRhythmSound(clip != null ? clip : defaultBeat, target ? 1f : .5f);
    }

    internal void PlayRhythmSound(AudioClip clip, float volume = 1f)
    {
        if (clip == null || LocalPlayer == null
            || (!puzzle.IsPawn(LocalPlayer) && !puzzle.IsOperator(LocalPlayer))) return;
        if (rhythmAudio == null)
        {
            rhythmAudio = gameObject.AddComponent<AudioSource>();
            rhythmAudio.playOnAwake = false;
            rhythmAudio.spatialBlend = 0f;
        }
        rhythmAudio.PlayOneShot(clip, volume * (SettingsManager.Instance != null ? SettingsManager.Instance.SfxVolume : 1f));
    }

    public void OnStateReceived(bool protectedCaptured)
    {
        selected = promotionFrom = promotionTo = -1;
        if (puzzle.Phase != LivingChessPhase.RhythmDuel && rhythm != null)
        {
            rhythm = null;
            if (puzzle.Solo && LocalPlayer != null) LocalPlayer.SetChessControl(boardOpen, boardOpen);
        }
        if (deathOverview && puzzle.Session != deathSession && puzzle.Phase == LivingChessPhase.Ready) EndDeathOverview();
        if (protectedCaptured)
        {
            BeginDeathOverview();
            if (deathOverview && puzzle.Phase == LivingChessPhase.Ended)
            {
                deathImpact = true;
                foreach (var renderer in deathRenderers) if (renderer != null) renderer.enabled = false;
            }
        }
        captured = protectedCaptured || (deathOverview && deathImpact);
    }
    private void Update()
    {
        FindLocalPlayer();
        if (glowVolume != null) glowVolume.weight = puzzle != null && puzzle.Active
            && (puzzle.IsOperator(LocalPlayer) || puzzle.IsPawn(LocalPlayer)) ? 1 : 0;
        if (puzzle == null || !puzzle.Active || LocalPlayer == null) return;
        bool pawn = puzzle.IsPawn(LocalPlayer), op = puzzle.IsOperator(LocalPlayer);
        if (!pawn && !op) return;
        if ((positionedSession != puzzle.Session || positionedAsPawn != pawn) && (puzzle.Phase == LivingChessPhase.Ready || puzzle.Phase == LivingChessPhase.Playing))
        {
            Release();
            positionedSession = puzzle.Session;
            positionedAsPawn = pawn;
            // Also works if the role snapshot arrives just before this player's spawn.
            if (op && puzzle.operatorSpawn != null) LocalPlayer.TeleportTo(puzzle.operatorSpawn.position, puzzle.operatorSpawn.rotation);
            if (pawn) LocalPlayer.TeleportTo(puzzle.largeBoard.PawnPosition + puzzle.largeBoard.Up * .04f, puzzle.largeBoard.Facing);
        }
        if (pawn || (rhythm != null && !watchingRhythm)) LocalPlayer.SetChessControl(true, deathOverview || rhythm != null);
        var keyboard = Keyboard.current;
        if (rhythm != null) { UpdateRhythm(keyboard); return; }
        if (keyboard == null) return;
        bool canInput = !PlayerInputBlocker.IsBlocked || boardOpen;
        if (canInput && op && puzzle.Phase == LivingChessPhase.Ended && !puzzle.solved && keyboard.rKey.wasPressedThisFrame)
        { puzzle.RequestRestart(puzzle.Session); return; }
        if (op && !boardOpen && !PlayerInputBlocker.IsBlocked && keyboard.eKey.wasPressedThisFrame
            && !AimingAtHourglass()
            && LocalPlayer.ViewCamera != null && Vector3.Distance(LocalPlayer.ViewCamera.transform.position, puzzle.smallBoard.Center) <= 3.5f)
            OpenBoard();
        if (boardOpen)
        {
            if (keyboard.escapeKey.wasPressedThisFrame) { CloseBoard(); return; }
            if (!puzzle.IsOperator(LocalPlayer)) { CloseBoard(); return; }
        }
        if (promotionTo >= 0 && boardOpen)
        {
            int choice = keyboard.digit1Key.wasPressedThisFrame ? 0 : keyboard.digit2Key.wasPressedThisFrame ? 1
                : keyboard.digit3Key.wasPressedThisFrame ? 2 : keyboard.digit4Key.wasPressedThisFrame ? 3 : -1;
            if (choice >= 0) Propose(new ChessMove(promotionFrom, promotionTo, "qrbn"[choice]));
            else if (keyboard.qKey.wasPressedThisFrame) { promotionFrom = promotionTo = selected = -1; puzzle.smallBoard.ClearMarks(); }
            return;
        }
        if (canInput)
        {
            if (keyboard.eKey.wasPressedThisFrame)
            {
                if (puzzle.Phase == LivingChessPhase.Ready)
                {
                    // Entering the table and readying require separate presses,
                    // regardless of whether the interactor or this Update runs first.
                    if ((pawn && !puzzle.PawnReady) ||
                        (op && !puzzle.OperatorReady && boardOpen && Time.frameCount > boardOpenedFrame))
                        puzzle.RequestReady(puzzle.Session);
                }
                else if ((pawn || puzzle.Solo) && !string.IsNullOrEmpty(puzzle.Proposal)) Confirm(true);
            }
            if ((pawn || puzzle.Solo) && keyboard.qKey.wasPressedThisFrame && !string.IsNullOrEmpty(puzzle.Proposal)) Confirm(false);
        }
        if (!boardOpen) return;
        if (op && keyboard.qKey.wasPressedThisFrame && !puzzle.Solo) CancelProposal();
        if (puzzle.Phase != LivingChessPhase.Playing || !puzzle.Match.Position.WhiteToMove || promotionTo >= 0 || !string.IsNullOrEmpty(puzzle.Proposal)) return;
        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame || cameraView == null) return;
        Vector2 point = mouse.position.ReadValue();
        int square = puzzle.smallBoard.PickSquare(cameraView.ScreenPointToRay(point));
        if (square >= 0) Click(square);
    }
    private bool AimingAtHourglass()
    {
        var interactor = LocalPlayer.GetComponent<PlayerInteractor>();
        return interactor != null && interactor.IsAimingAtChessHourglass();
    }

    private void Click(int square)
    {
        var legal = puzzle.Match.Position.LegalMoves();
        if (selected >= 0)
        {
            var candidates = legal.FindAll(m => m.From == selected && m.To == square);
            if (candidates.Count > 1) { promotionFrom = selected; promotionTo = square; return; }
            if (candidates.Count == 1) { Propose(candidates[0]); return; }
        }
        char piece = puzzle.Match.Position.Board[square];
        selected = piece != '\0' && ChessPosition.IsWhite(piece) ? square : -1;
        puzzle.smallBoard.MarkSelection(selected, legal);
    }
    private void Propose(ChessMove move)
    { selected = promotionFrom = promotionTo = -1; puzzle.RequestProposal(move.Uci, puzzle.Revision, puzzle.Session); }
    private void Confirm(bool accept) => puzzle.RequestConfirm(accept, puzzle.ProposalId, puzzle.Revision, puzzle.Session);
    private void CancelProposal() => puzzle.RequestProposal("", puzzle.Revision, puzzle.Session);
    private void LateUpdate()
    {
        if (puzzle == null || !puzzle.Active || LocalPlayer == null) return;
        if (puzzle.IsPawn(LocalPlayer))
        {
            // No WASD/jump/gravity: only authoritative piece animation determines position.
            if (!captured) LocalPlayer.TeleportTo(puzzle.largeBoard.PawnPosition + puzzle.largeBoard.Up * .04f, LocalPlayer.transform.rotation);
            if (deathOverview && LocalPlayer.ViewCamera != null)
            {
                var camera = LocalPlayer.ViewCamera;
                Vector3 shake = Vector3.zero;
                if (shakeTime > 0) { shakeTime -= Time.unscaledDeltaTime; shake = UnityEngine.Random.insideUnitSphere * shakeAmount * Mathf.Clamp01(shakeTime / .45f); }
                camera.transform.SetPositionAndRotation(overviewPosition + shake, overviewRotation);
                camera.fieldOfView = overviewFov;
                return;
            }
            var view = LocalPlayer.ViewCamera;
            if (view != null)
            {
                view.transform.localPosition -= shakeOffset;
                shakeOffset = Vector3.zero;
                if (shakeTime > 0)
                {
                    shakeTime -= Time.unscaledDeltaTime;
                    shakeOffset = UnityEngine.Random.insideUnitSphere * shakeAmount * Mathf.Clamp01(shakeTime / .45f);
                    view.transform.localPosition += shakeOffset;
                }
            }
        }
        if (!boardOpen || cameraView == null) return;
        var board = puzzle.smallBoard;
        Vector3 target = board.Center + board.Up * board.CellSize * 12 - board.Forward * board.CellSize * 6.5f;
        Quaternion rotation = Quaternion.LookRotation(board.Center - target, board.Up);
        float amount = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 12);
        cameraView.transform.position = Vector3.Lerp(cameraView.transform.position, target, amount);
        cameraView.transform.rotation = Quaternion.Slerp(cameraView.transform.rotation, rotation, amount);
        cameraView.fieldOfView = Mathf.Lerp(cameraView.fieldOfView, 48, amount);
        PlayerInputBlocker.SetBlocked(true); Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
    }
    private void OnCaptureThreat()
    {
        BeginDeathOverview();
    }
    private void OnImpact(Vector3 point, float power, bool protectedVictim)
    {
        FindLocalPlayer();
        if (LocalPlayer == null || !puzzle.IsPawn(LocalPlayer)) return;
        float distance = Vector3.Distance(LocalPlayer.transform.position, point);
        shakeAmount = puzzle.shakeStrength * power / Mathf.Max(1, distance / puzzle.largeBoard.CellSize);
        shakeTime = .45f;
        if (protectedVictim)
        {
            BeginDeathOverview(); deathImpact = true; captured = true;
            foreach (var renderer in deathRenderers) if (renderer != null) renderer.enabled = false;
        }
    }
    private void Styles()
    {
        if (statusStyle != null) return;
        statusStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, alignment = TextAnchor.UpperCenter, font = puzzle.hudFont, richText = true };
        controlsStyle = new GUIStyle(statusStyle) { alignment = TextAnchor.LowerRight };
        rhythmStyle = new GUIStyle(statusStyle) { alignment = TextAnchor.MiddleCenter, font = GUI.skin.font };
        statusStyle.normal.textColor = controlsStyle.normal.textColor = rhythmStyle.normal.textColor = new Color(1, .97f, .88f);
    }
    private static string HudMessage(string message)
    {
        // Keep key instructions exclusively in the bottom-right controls.
        switch (message)
        {
            case "Protect your partner on E2. Both players press Ready.": return "Protect your partner on E2. Both players must be ready.";
            case "SOLO TEST: operate the board and press E to confirm your own proposal.": return "Solo test: choose and confirm your own moves.";
            case "Operator ready. Waiting for your partner's E.": return "Operator ready. Waiting for your partner.";
            case "Partner: E to confirm, Q to reject. White's clock is running.": return "Waiting for your partner's decision. White's clock is running.";
            default: return message;
        }
    }
    private string Controls(bool op, bool pawn)
    {
        string result = "";
        if (puzzle.Phase == LivingChessPhase.RhythmDuel) return "";
        if (puzzle.Phase == LivingChessPhase.Ready && (pawn || (op && boardOpen)))
            result = (pawn ? puzzle.PawnReady : puzzle.OperatorReady) ? "Ready - waiting for your partner" : "E - Ready";
        else if (puzzle.Phase == LivingChessPhase.Ended && op && !puzzle.solved) result = "R - Restart";
        else if (promotionTo >= 0)
            result = "1 - Queen   2 - Rook\n3 - Bishop   4 - Knight\nQ - Cancel";
        else if (!string.IsNullOrEmpty(puzzle.Proposal))
            result = pawn || puzzle.Solo ? "E - Confirm\nQ - Reject"
                : "Q - Cancel proposal";
        else if (op && boardOpen && puzzle.Phase == LivingChessPhase.Playing)
            result = "Left click - Select piece / destination";
        if (op) result += (result.Length > 0 ? "\n" : "") + (boardOpen
            ? "Esc - Leave table"
            : "E near table - Use board");
        if (op && !boardOpen && puzzle.CanSwapRooms) result += "\nE on hourglass - Swap rooms";
        return result.Trim();
    }
    private static void DrawText(Rect rect, string value, GUIStyle style)
    {
        Color foreground = style.normal.textColor;
        style.normal.textColor = new Color(0, 0, 0, .85f);
        GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), value, style);
        style.normal.textColor = foreground; GUI.Label(rect, value, style);
    }
    private void OnGUI()
    {
        if (puzzle == null || !puzzle.Active || LocalPlayer == null || !(puzzle.IsOperator(LocalPlayer) || puzzle.IsPawn(LocalPlayer))) return;
        Styles(); int oldDepth = GUI.depth; GUI.depth = -500;
        float scale = Mathf.Clamp(Screen.height / 900f, .65f, 1.6f), margin = 24 * scale;
        statusStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(puzzle.statusFontSize * scale));
        controlsStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(puzzle.controlsFontSize * scale));
        if (rhythm != null) DrawRhythm(scale);
        string rule = "Win the game and keep your partner alive.";
        string status = rule;
        if (puzzle.EngineLabel.StartsWith("Stockfish", System.StringComparison.Ordinal))
            status += "\nLast Black move: " + puzzle.EngineLabel.Replace(" (approx.)", "");
        else if (puzzle.EngineLabel.StartsWith("Built-in", System.StringComparison.Ordinal))
            status += "\nLast Black move: Custom Chess AI";
        status += "\n" + HudMessage(puzzle.Message);
        if (!string.IsNullOrEmpty(puzzle.Proposal))
        {
            string uci = puzzle.Proposal;
            int from = (uci[1] - '1') * 8 + uci[0] - 'a';
            status += "\n" + PieceName(puzzle.Match.Position.Board[from]) + ": "
                + uci.Substring(0, 2).ToUpperInvariant() + " -> " + uci.Substring(2, 2).ToUpperInvariant();
            if (uci.Length > 4) status += " - promote to " + PieceName(uci[4]);
        }
        if (promotionTo >= 0) status += "\n" + "Choose your promotion piece.";
        float width = Mathf.Min(Screen.width - margin * 2, 1100 * scale);
        float statusHeight = statusStyle.CalcHeight(new GUIContent(status), width);
        DrawText(new Rect((Screen.width - width) * .5f, margin, width, statusHeight), status, statusStyle);
        string controls = Controls(puzzle.IsOperator(LocalPlayer), puzzle.IsPawn(LocalPlayer));
        float controlWidth = Mathf.Min(Screen.width - margin * 2, 570 * scale * Mathf.Max(1f, puzzle.controlsFontSize / 24f));
        float controlHeight = controlsStyle.CalcHeight(new GUIContent(controls), controlWidth);
        DrawText(new Rect(Screen.width - margin - controlWidth, Screen.height - margin - controlHeight, controlWidth, controlHeight),
            controls, controlsStyle);
        GUI.depth = oldDepth;
    }

    private void DrawRhythm(float scale)
    {
        float width = Mathf.Min(Screen.width - 24, 640 * scale), height = 240 * scale;
        var panel = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
        Fill(panel, new Color(.05f, .07f, .09f, .95f));
        int count = rhythm.Patterns.Length;
        int round = Mathf.Clamp(rhythmRound, 0, count - 1);
        float row = 40 * scale;
        rhythmStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(Mathf.Min(23 * scale, width / 24)));
        void Label(int line, string value) => DrawText(new Rect(panel.x, panel.y + row * line, width, row), value, rhythmStyle);
        Label(0, rhythmTitle + "   " + (round + 1) + "/" + count);
        if (rhythmRound >= count)
        {
            Label(2, "Score " + localScore + "  ·  Target " + count * LivingChessRhythm.PassingPointsPerRound);
            Label(3, watchingRhythm ? "Waiting for your partner\u2019s result..." : "Resolving duel...");
            return;
        }
        string pattern = rhythm.Patterns[round];
        float keySpacing = Mathf.Min(42 * scale, width / (pattern.Length + 1));
        float firstKey = panel.center.x - keySpacing * (pattern.Length - 1) * .5f;
        for (int i = 0; i < pattern.Length; i++)
        {
            var center = new Vector2(firstKey + keySpacing * i, panel.y + row * 1.42f);
            bool wrong = (submittedRound == round && rhythmRoundScores[round] == 0)
                || (i == wrongArrowIndex && Time.unscaledTime < wrongArrowUntil);
            bool correct = watchingRhythm ? submittedRound == round && rhythmRoundScores[round] > 0 : i < enteredKeys.Length;
            var sprites = wrong ? puzzle.wrongArrows : correct ? puzzle.correctArrows : puzzle.defaultArrows;
            var sprite = sprites.ForDirection(pattern[i]);
            if (sprite != null && !sprite.packed)
            {
                var texture = sprite.texture;
                var source = sprite.rect;
                float size = keySpacing * .96f;
                var targetRect = new Rect(center.x - size * .5f, center.y - size * .5f, size, size);
                var uv = new Rect(source.x / texture.width, source.y / texture.height,
                    source.width / texture.width, source.height / texture.height);
                GUI.DrawTextureWithTexCoords(targetRect, texture, uv);
            }
            else
            {
                Color color = wrong ? new Color(1f, .28f, .28f) : correct ? new Color(.56f, .94f, .75f) : Color.white;
                DrawArrow(center, pattern[i], Mathf.Min(21 * scale, keySpacing * .65f), color);
            }
        }
        float elapsed = Mathf.Max(0, Time.unscaledTime - rhythmStart - round * rhythm.RoundSeconds);
        var track = new Rect(panel.x + width * .1f, panel.y + row * 2.2f, width * .8f, 12 * scale);
        Fill(track, new Color(.26f, .3f, .35f));
        float target = track.x + track.width * rhythm.BeatSeconds / rhythm.RoundSeconds;
        float window = track.width * rhythm.TimingWindow / rhythm.RoundSeconds;
        Fill(new Rect(target - window, track.y, window * 2, track.height), new Color(.16f, .48f, .36f));
        Fill(new Rect(target - scale, track.y - 4 * scale, scale * 2, track.height + 8 * scale), new Color(.55f, .92f, .70f));
        float cursor = track.x + track.width * Mathf.Clamp01(elapsed / rhythm.RoundSeconds);
        Fill(new Rect(cursor - 2 * scale, track.y - 5 * scale, 4 * scale, track.height + 10 * scale), Color.white);
        Label(3, watchingRhythm ? "Your partner is dueling. Hold your move." : "Enter the arrows, then hit SPACE on the marker");
        Label(4, grade + "   ·   Score " + localScore + "   ·   Target " + count * LivingChessRhythm.PassingPointsPerRound);
    }

    private static void DrawArrow(Vector2 center, char direction, float size, Color color)
    {
        Matrix4x4 matrix = GUI.matrix;
        float angle = direction == '0' ? 180 : direction == '1' ? -90 : direction == '2' ? 90 : 0;
        GUIUtility.RotateAroundPivot(angle, center);
        float line = size * .14f;
        Fill(new Rect(center.x - size * .5f, center.y - line * .5f, size, line), color);
        var tip = new Vector2(center.x + size * .46f, center.y);
        Matrix4x4 shaft = GUI.matrix;
        GUIUtility.RotateAroundPivot(45, tip);
        Fill(new Rect(tip.x - size * .56f, tip.y - line * .5f, size * .56f, line), color);
        GUI.matrix = shaft;
        GUIUtility.RotateAroundPivot(-45, tip);
        Fill(new Rect(tip.x - size * .56f, tip.y - line * .5f, size * .56f, line), color);
        GUI.matrix = matrix;
    }

    private static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    public static string PieceName(char type)
    {
        switch (char.ToLowerInvariant(type))
        { case 'k': return "King"; case 'q': return "Queen"; case 'r': return "Rook"; case 'b': return "Bishop"; case 'n': return "Knight"; default: return "Pawn"; }
    }
    private void OnDestroy()
    {
        Release();
        if (puzzle != null && puzzle.largeBoard != null)
        { puzzle.largeBoard.Impact -= OnImpact; puzzle.largeBoard.ProtectedCaptureThreat -= OnCaptureThreat; }
        if (activeView == this) activeView = null;
        if (defaultBeat != null) Destroy(defaultBeat);
        if (glowVolume != null) Destroy(glowVolume.gameObject);
        if (glowBloom != null) Destroy(glowBloom);
        if (glowProfile != null) Destroy(glowProfile);
    }
}
