using System;
using System.Collections.Generic;
using PurrNet;
using TMPro;
using UnityEngine;

[Serializable]
public class GlassBridgeRow
{
    public GlassBridgePanel left;
    public GlassBridgePanel right;
}

[Serializable]
public class GlassBridgeQuestion
{
    public string id;
    [TextArea] public string question;
    public string correctAnswer;
    public string wrongAnswer;
}

public enum GlassBridgePhase { Inactive, Waiting, Running, Falling, Completed, SelectingSubject }

public class GlassBridgePuzzleManager : PuzzleBase
{
    [Header("Hub")]
    [SerializeField] private LevelSelectionManager levelSelectionManager;
    [SerializeField] private int bridgeLevelIndex = 3;
    [Header("Safe first pair (no question)")]
    [SerializeField] private GlassBridgePanel startLeft;
    [SerializeField] private GlassBridgePanel startRight;
    [Header("Question pairs, ordered from start to finish")]
    [SerializeField] private GlassBridgeRow[] rows;
    [SerializeField] private BoxCollider finishZone;
    [SerializeField] private GlassBridgeQuestion[] questions;
    [Header("Vietnamese subject banks (override the legacy Questions list)")]
    [SerializeField] private GlassBridgeQuestionSet[] questionSets;
    [SerializeField] private TMP_FontAsset vietnameseFont;
    [SerializeField] private Font pickerFont;
    public GlassBridgeQuestionSet[] QuestionSets => questionSets;
    public Font PickerFont => pickerFont;
    public bool SelectionOpen { get; private set; }
    public int SelectionSession { get; private set; }
    private GlassBridgePhase displayedState;
    public bool CanChangeSubject => !solved && (displayedState == GlassBridgePhase.Waiting || displayedState == GlassBridgePhase.Running);
    private string chooserOwner = "", partnerOwner = "";
    private int selectedSubject = -1;
    private GlassBridgeSubjectPicker picker;
    private GlassBridgeQuestionDeck deck;
    public bool LocalIsParticipant => FindLocalParticipant() != null;
    public bool LocalCanChoose
    {
        get { var player = FindLocalParticipant(); return player != null && player.owner.ToString() == chooserOwner; }
    }
    private PlayerController FindLocalParticipant()
    {
        foreach (var player in FindObjectsByType<PlayerController>(FindObjectsSortMode.None))
            if (player.isOwner && (player.owner.ToString() == chooserOwner || player.owner.ToString() == partnerOwner)) return player;
        return null;
    }
    private TMP_FontAsset runtimeFont;
    private void Awake()
    {
        picker = gameObject.AddComponent<GlassBridgeSubjectPicker>(); picker.manager = this;
        if (pickerFont != null)
        {
            runtimeFont = TMP_FontAsset.CreateFontAsset(pickerFont, 90, 9,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 2048);
            runtimeFont.name = "Glass Bridge Vietnamese - Daruma";
            runtimeFont.isMultiAtlasTexturesEnabled = true;
            var characters = new System.Text.StringBuilder("Chọn chủ đề câu hỏi để bắt đầu. Cả hai cùng lên cặp kính đầu tiên. CẦU ĐÃ SẬP! Đang bắt đầu lại... ĐÃ VƯỢT QUA CẦU! SẴN SÀNG Hãy đến đích! 0123456789/:!?.,+-=%");
            var banks = questionSets != null && questionSets.Length > 0 ? questionSets
                : Resources.LoadAll<GlassBridgeQuestionSet>("GlassBridgeQuestions");
            foreach (var bank in banks)
                if (bank != null && bank.questions != null)
                    foreach (var q in bank.questions)
                        if (q != null) characters.Append(q.question).Append(q.correctAnswer).Append(q.wrongAnswer);
            runtimeFont.TryAddCharacters(characters.ToString().Normalize(System.Text.NormalizationForm.FormC), out string missing);
            if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("Glass bridge font is missing characters: " + missing, this);
            vietnameseFont = runtimeFont;
        }
    }
    [Header("Display")]
    [SerializeField] private TMP_Text questionDisplay;
    [SerializeField] private TMP_Text timerDisplay;
    [Header("Rules")]
    [Tooltip("Set before entering the bridge: 1 for solo testing, 2 for co-op.")]
    [SerializeField, Range(1, 2)] private int requiredPlayers = 2;
    [SerializeField, Min(1f)] private float roundSeconds = 60f;
    [SerializeField, Min(0.5f)] private float fallSeconds = 3f;
    [SerializeField] private Transform fallBoundary;

    private GlassBridgePhase phase;
    private PlayerController[] participants;
    private int activePlayerCount = 2;
    private int[] questionIndices;
    private bool[] correctOnRight;
    private bool[] broken;
    private int currentRow;
    private float remaining;
    private float nextPublish;
    [Header("Bridge SFX (optional, plays on both clients)")]
    [SerializeField] private AudioClip roundStartSound;
    [SerializeField] private AudioClip safeRowSound;
    [SerializeField] private AudioClip countdownTickSound;
    [SerializeField] private AudioClip failureSound;
    [SerializeField] private AudioClip timeoutSound;
    [SerializeField] private AudioClip resetSound;
    [SerializeField, Range(0f, 1f)] private float bridgeSfxVolume = 0.7f;
    [SerializeField, Min(1)] private int warningSeconds = 10;
    private AudioSource bridgeSfx;
    private int lastWarningSecond;
    private bool hasSnapshot;

    // One-shots are deliberately not buffered: late joiners hear no stale cues.
    [ObserversRpc(runLocally: true)]
    private void PlayBridgeSound(int cue)
    {
        AudioClip clip = cue == 0 ? roundStartSound : cue == 1 ? safeRowSound
            : cue == 2 ? countdownTickSound : cue == 3 ? failureSound
            : cue == 4 ? timeoutSound : resetSound;
        if (clip == null) return;
        if (bridgeSfx == null)
        {
            bridgeSfx = gameObject.AddComponent<AudioSource>();
            bridgeSfx.playOnAwake = false;
            bridgeSfx.spatialBlend = 0f;
        }
        bridgeSfx.PlayOneShot(clip, bridgeSfxVolume * (SettingsManager.Instance != null ? SettingsManager.Instance.SfxVolume : 1f));
    }

    // Called only by the server when entering/leaving through the hub.
    public void OnLevelEntered(int levelIndex)
    {
        if (!isServer) return;
        if (levelIndex != bridgeLevelIndex)
        {
            phase = GlassBridgePhase.Inactive;
            selectedSubject = -1; deck = null; questionIndices = null; SelectionSession++;
            ShowSubjectSelection(false, chooserOwner, partnerOwner, SelectionSession);
            Publish();
            return;
        }
        bool keepSubject = phase == GlassBridgePhase.Falling && selectedSubject >= 0;
        phase = GlassBridgePhase.Inactive;
        if (!ValidateSetup()) return;
        activePlayerCount = WaitForPlayersState.PlayerCountOr(Mathf.Clamp(requiredPlayers, 1, 2));
        participants = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        Array.Sort(participants, (a, b) => string.CompareOrdinal(a.owner.ToString(), b.owner.ToString()));
        if (participants.Length != activePlayerCount)
        {
            Debug.LogWarning($"Glass bridge requires {activePlayerCount} spawned player(s), found {participants.Length}. Set Required Players before entering the bridge.", this);
            return;
        }
        solved = false;
        if (keepSubject) { ResetRound(); return; }
        selectedSubject = -1; deck = null; questionIndices = null; SelectionSession++;
        chooserOwner = participants[0].owner.ToString(); partnerOwner = participants.Length > 1 ? participants[1].owner.ToString() : "";
        if (questionSets != null && questionSets.Length > 0)
        {
            broken = new bool[rows.Length * 2 + 2]; remaining = 0; phase = GlassBridgePhase.SelectingSubject;
            ShowSubjectSelection(true, chooserOwner, partnerOwner, SelectionSession); Publish();
        }
        else ResetRound();
    }

    private bool ValidateSetup()
    {
        if (rows == null || rows.Length == 0 || startLeft == null || startRight == null
            || finishZone == null || fallBoundary == null || levelSelectionManager == null)
        {
            Debug.LogError("Glass bridge: assign rows, start pair, finish zone, fall boundary and hub manager.", this);
            return false;
        }
        foreach (var row in rows)
            if (row == null || row.left == null || row.right == null) return false;
        if (questionSets == null || questionSets.Length == 0)
            questionSets = Resources.LoadAll<GlassBridgeQuestionSet>("GlassBridgeQuestions");
        if (questionSets != null && questionSets.Length > 0)
        {
            foreach (var set in questionSets)
                if (set == null || !set.Validate(Mathf.Max(2, rows.Length), out _))
                { Debug.LogError("Glass bridge: invalid subject bank.", this); return false; }
            return true;
        }
        if (questions == null || questions.Length == 0)
            questions = GlassBridgeQuestionBank.CreateDefault();
        foreach (var q in questions)
            if (q == null || string.IsNullOrWhiteSpace(q.question)
                || string.IsNullOrWhiteSpace(q.correctAnswer) || string.IsNullOrWhiteSpace(q.wrongAnswer)
                || q.correctAnswer == q.wrongAnswer)
            {
                Debug.LogError("Glass bridge: every question needs two distinct, nonempty answers.", this);
                return false;
            }
        if (questions.Length < Mathf.Max(2, rows.Length))
        {
            Debug.LogError("Glass bridge: provide at least one unique question per row.", this);
            return false;
        }
        return true;
    }

    private void ResetRound()
    {
        if (deck == null) deck = new GlassBridgeQuestionDeck(questions.Length, UnityEngine.Random.Range(0, int.MaxValue));
        questionIndices = deck.Draw(rows.Length);
        correctOnRight = new bool[rows.Length];
        broken = new bool[rows.Length * 2 + 2];
        for (int i = 0; i < rows.Length; i++) correctOnRight[i] = UnityEngine.Random.value > 0.5f;
        currentRow = 0;
        remaining = roundSeconds;
        lastWarningSecond = int.MaxValue;
        phase = GlassBridgePhase.Waiting;
        Publish();
    }

    private void Update()
    {
        if (!isServer || phase == GlassBridgePhase.Inactive || phase == GlassBridgePhase.Completed) return;
        if (participants == null || participants.Length != activePlayerCount || participants[0] == null
            || (activePlayerCount == 2 && participants[1] == null))
        {
            phase = GlassBridgePhase.Inactive;
            ShowSubjectSelection(false, chooserOwner, partnerOwner, ++SelectionSession);
            Publish();
            return;
        }
        if (phase == GlassBridgePhase.Falling)
        {
            remaining -= Time.deltaTime;
            if (remaining <= 0f)
            {
                PlayBridgeSound(5);
                levelSelectionManager.RestartLevel(bridgeLevelIndex);
            }
            return;
        }
        Vector3 a = Foot(participants[0]);
        // Reuse the solo player's position so all bridge checks follow the same rules.
        Vector3 b = activePlayerCount == 2 ? Foot(participants[1]) : a;
        if (a.y < fallBoundary.position.y || b.y < fallBoundary.position.y)
        {
            Fail();
            return;
        }
        bool beforeStart = phase == GlassBridgePhase.Waiting || phase == GlassBridgePhase.SelectingSubject;
        if (beforeStart && (InFinish(a) || InFinish(b)))
        {
            Fail();
            return;
        }
        if (phase == GlassBridgePhase.SelectingSubject) return;
        if (phase == GlassBridgePhase.Waiting)
        {
            if (OnStart(a) && OnStart(b))
            {
                phase = GlassBridgePhase.Running;
                Publish();
                PlayBridgeSound(0);
            }
            return;
        }
        remaining -= Time.deltaTime;
        if (remaining <= 0f) { Fail(true); return; }
        int second = Mathf.CeilToInt(remaining);
        if (second <= warningSeconds && second < lastWarningSecond)
        {
            lastWarningSecond = second;
            PlayBridgeSound(2);
        }
        // All incorrect panes break, even if someone tries to skip a row.
        for (int i = 0; i < rows.Length; i++)
        {
            var wrong = correctOnRight[i] ? rows[i].left : rows[i].right;
            if (wrong.IsUnder(a) || wrong.IsUnder(b))
            {
                broken[2 + i * 2 + (correctOnRight[i] ? 0 : 1)] = true;
                Publish();
                return;
            }
        }
        if (currentRow < rows.Length)
        {
            var safe = correctOnRight[currentRow] ? rows[currentRow].right : rows[currentRow].left;
            if (safe.IsUnder(a) && safe.IsUnder(b)) { currentRow++; Publish(); PlayBridgeSound(1); }
        }
        else if (InFinish(a) && InFinish(b))
        {
            Complete();
            return;
        }
        if (Time.time >= nextPublish) { nextPublish = Time.time + 0.2f; Publish(); }
    }

    private static Vector3 Foot(PlayerController player)
    {
        var cc = player.GetComponent<CharacterController>();
        return cc != null ? player.transform.TransformPoint(cc.center - Vector3.up * cc.height * 0.5f)
            : player.transform.position;
    }

    private bool OnStart(Vector3 foot)
    {
        const float standingTolerance = .18f;
        return startLeft.IsUnder(foot, standingTolerance) || startRight.IsUnder(foot, standingTolerance);
    }
    private bool InFinish(Vector3 foot) => (finishZone.ClosestPoint(foot + Vector3.up * 0.1f)
        - (foot + Vector3.up * 0.1f)).sqrMagnitude < 0.001f;

    private void Fail(bool timedOut = false)
    {
        if (phase == GlassBridgePhase.SelectingSubject)
            ShowSubjectSelection(false, chooserOwner, partnerOwner, SelectionSession);
        PlayBridgeSound(timedOut ? 4 : 3);
        phase = GlassBridgePhase.Falling;
        remaining = fallSeconds;
        for (int i = 0; i < broken.Length; i++) broken[i] = true;
        Publish();
    }

    private void Complete()
    {
        phase = GlassBridgePhase.Completed;
        // Hub levels can be entered in any order; don't depend on the sequential puzzle index.
        solved = true;
        levelSelectionManager.NotifyPuzzleCompleted(this);
        Publish();
        levelSelectionManager.ReturnPlayersToHub();
    }

    [ObserversRpc(runLocally: true)]
    private void ShowCompletion()
    {
        if (InstanceHandler.TryGetInstance(out GameViewManager views)) views.ShowView<PuzzleSolvedView>();
    }

    private void Publish()
    {
        // PurrNet's plain string serializer stores only 8 bits per character.
        // Vietnamese must use StringUTF8, including each element of answer arrays.
        StringUTF8[] left = new StringUTF8[rows == null ? 0 : rows.Length];
        StringUTF8[] right = new StringUTF8[left.Length];
        string prompt = "";
        if (questionIndices != null && questionIndices.Length == left.Length)
        {
            for (int i = 0; i < left.Length; i++)
            {
                var q = questions[questionIndices[i]];
                left[i] = correctOnRight[i] ? q.wrongAnswer : q.correctAnswer;
                right[i] = correctOnRight[i] ? q.correctAnswer : q.wrongAnswer;
            }
            prompt = currentRow < rows.Length ? $"{currentRow + 1}/{rows.Length}\n{questions[questionIndices[currentRow]].question}"
                : activePlayerCount == 1 ? "Hãy đến đích!" : "Cả hai người phải cùng đến đích!";
        }
        ApplySnapshot((int)phase, activePlayerCount, remaining, prompt, left, right, broken ?? Array.Empty<bool>());
    }

    [ObserversRpc(runLocally: true, bufferLast: true)]
    private void ApplySnapshot(int state, int playerCount, float seconds, StringUTF8 prompt, StringUTF8[] left, StringUTF8[] right, bool[] shattered)
    {
        var displayedPhase = (GlassBridgePhase)state;
        displayedState = displayedPhase;
        bool playBreak = hasSnapshot && displayedPhase == GlassBridgePhase.Running;
        hasSnapshot = true;
        if (questionDisplay != null)
            questionDisplay.text = displayedPhase == GlassBridgePhase.Waiting
                ? (playerCount == 1 ? "Nhảy lên cặp kính đầu tiên để bắt đầu." : "Cả hai cùng lên cặp kính đầu tiên để bắt đầu.")
                : displayedPhase == GlassBridgePhase.Falling ? "CẦU ĐÃ SẬP!\nĐang bắt đầu lại..."
                : displayedPhase == GlassBridgePhase.Completed ? "ĐÃ VƯỢT QUA CẦU!"
                : displayedPhase == GlassBridgePhase.SelectingSubject ? "Chọn chủ đề câu hỏi để bắt đầu." : prompt.value;
        ApplyVietnameseFont(questionDisplay, vietnameseFont);
        ApplyVietnameseFont(timerDisplay, vietnameseFont);
        if (timerDisplay != null)
            timerDisplay.text = displayedPhase == GlassBridgePhase.Running ? Mathf.CeilToInt(Mathf.Max(0f, seconds)).ToString()
                : displayedPhase == GlassBridgePhase.Waiting ? "SẴN SÀNG" : "";
        if (shattered.Length != left.Length * 2 + 2) return;
        startLeft.SetBroken(shattered[0], playBreak);
        startRight.SetBroken(shattered[1], playBreak);
        // Keep the question panes visible, but only let them support players once the round starts.
        bool supportEnabled = displayedPhase == GlassBridgePhase.Running || displayedPhase == GlassBridgePhase.Completed;
        for (int i = 0; i < left.Length; i++)
        {
            rows[i].left.ShowAnswer(left[i].value);
            rows[i].right.ShowAnswer(right[i].value);
            rows[i].left.SetAnswerFont(vietnameseFont);
            rows[i].right.SetAnswerFont(vietnameseFont);
            rows[i].left.SetBroken(shattered[2 + i * 2], playBreak, supportEnabled);
            rows[i].right.SetBroken(shattered[3 + i * 2], playBreak, supportEnabled);
        }
    }

    public static void ApplyVietnameseFont(TMP_Text label, TMP_FontAsset font)
    {
        if (label == null || font == null) return;
        label.font = font;
        label.fontSharedMaterial = font.material;
        if (!string.IsNullOrEmpty(label.text)) label.text = label.text.Normalize(System.Text.NormalizationForm.FormC);
    }

    [ObserversRpc(runLocally: true, bufferLast: true)]
    private void ShowSubjectSelection(bool show, string chooser, string partner, int session)
    {
        SelectionOpen = show; chooserOwner = chooser; partnerOwner = partner; SelectionSession = session;
        if (!show && picker != null) picker.Release();
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestSubject(int index, int session, RPCInfo info = default)
    {
        if (!isServer || phase != GlassBridgePhase.SelectingSubject || session != SelectionSession
            || levelSelectionManager.CurrentLevelIndex != bridgeLevelIndex || participants == null || participants.Length == 0
            || participants[0] == null || participants[0].owner != info.sender || index < 0 || index >= questionSets.Length) return;
        var set = questionSets[index];
        if (set == null || !set.Validate(Mathf.Max(2, rows.Length), out _)) return;
        selectedSubject = index; questions = set.questions; questionIndices = null;
        deck = new GlassBridgeQuestionDeck(questions.Length, UnityEngine.Random.Range(0, int.MaxValue));
        ResetRound(); ShowSubjectSelection(false, chooserOwner, partnerOwner, SelectionSession);
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestChangeSubject(int session, RPCInfo info = default)
    {
        if (!isServer || solved || session != SelectionSession || levelSelectionManager.CurrentLevelIndex != bridgeLevelIndex
            || (phase != GlassBridgePhase.Waiting && phase != GlassBridgePhase.Running) || participants == null) return;
        foreach (var player in participants)
        {
            if (player == null || player.owner != info.sender) continue;
            var interactor = player.GetComponent<PlayerInteractor>();
            if (interactor == null) return;
            foreach (var button in FindObjectsByType<GlassBridgeChangeSubjectButton>(FindObjectsSortMode.None))
                if (button.Puzzle == this && button.CanInteract && button.IsWithinReach(interactor.InteractionOrigin))
                {
                    // Restart teleports both players to safety before the new selection opens.
                    phase = GlassBridgePhase.Inactive; selectedSubject = -1; deck = null;
                    levelSelectionManager.RestartLevel(bridgeLevelIndex);
                    return;
                }
        }
    }
    [ServerRpc(requireOwnership: false)]
    public void RequestPickerReturn(int session, RPCInfo info = default)
    {
        if (!isServer || phase != GlassBridgePhase.SelectingSubject || session != SelectionSession
            || levelSelectionManager.CurrentLevelIndex != bridgeLevelIndex || participants == null) return;
        foreach (var player in participants)
            if (player != null && player.owner == info.sender) { levelSelectionManager.ReturnPlayersToHub(); return; }
    }
    protected override void OnDestroy()
    { if (picker != null) picker.Release(); if (runtimeFont != null) Destroy(runtimeFont); base.OnDestroy(); }

}
