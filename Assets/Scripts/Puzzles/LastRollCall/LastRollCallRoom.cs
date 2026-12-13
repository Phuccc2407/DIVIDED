using System.Collections;
using System.Collections.Generic;
using PurrNet;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

public sealed class LastRollCallRoom : PuzzleBase
{
    [Header("Optional visual replacements (visual-only prefabs)")]
    [SerializeField] private GameObject teacherModel, studentModel, deskModel, chairModel, paperModel;
    [SerializeField] private Transform entranceAnchor, classroomAnchor;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Font fontSource;
    [SerializeField] private TextAsset questionBank;
    [Header("Timing")]
    [SerializeField, Min(1)] private float answerSeconds = 20;
    [SerializeField, Min(1)] private int rounds = 5;
    [SerializeField, Min(0)] private float silenceSeconds = 1.2f;
    [SerializeField, Range(0, .1f)] private float shake = .025f;
    [SerializeField] private bool reduceFlashing;
    [Header("3D sound clips")]
    [SerializeField] private AudioClip pencil, paper, footsteps, chair, report, fluorescent;

    private enum Phase { Outside, Waiting, Writing, Answering, Grading, Retry }
    private readonly PlayerController[] human = new PlayerController[2];
    private readonly string[] owners = new string[2];
    private readonly Transform[] seats = new Transform[8];
    private readonly Transform[] chairs = new Transform[8];
    private readonly Transform[] papers = new Transform[8];
    private readonly GameObject[] pupils = new GameObject[8];
    private readonly GameObject[] stains = new GameObject[8];
    private readonly TextMeshPro[] sheets = new TextMeshPro[8];
    private readonly GameObject[] gradingCards = new GameObject[8];
    private readonly string[] revealedAnswers = new string[8];
    private readonly List<Renderer> hiddenStandingModels = new();
    private readonly HashSet<PlayerController> positioned = new();
    private readonly int[] answers = new int[8];
    private readonly List<RollCallQuestion>[] decks = { new(), new(), new() };
    private readonly string[] lastQuestion = new string[3];
    private LevelSelectionManager levels;
    private Transform room, entrance, teacher, chalk;
    private TextMeshPro board;
    private Light roomLight;
    private AudioSource pencilLoop;
    private Coroutine flow, blackout, writing;
    private RollCallQuestion question;
    private Phase phase;
    private int levelIndex, round, revision, dead, submitted, required;
    private double deadline;
    private float displayDeadline;
    private string draft = "", feedback = "";
    private bool typing;
    private int typingOpenedFrame;
    private GameObject hud;
    private TMP_InputField input;
    private TextMeshProUGUI status;
    private PlayerController localSeat;
    private CharacterController seatedCollider;
    private TMP_FontAsset generatedFont;
    private Vector3 teacherHome;
    private Vector3 shakeOffset;
    private Transform shakeCamera;
    private float shakeUntil;
    private readonly List<AudioClip> generatedClips = new();
    public int LevelIndex => levelIndex;

    private void Awake()
    {
        levels = GetComponent<LevelSelectionManager>();
        if (!levels) return;
        var asset = questionBank ? questionBank : Resources.Load<TextAsset>("LastRollCallQuestions");
        if (!asset) { Debug.LogError("The Last Roll Call question bank is missing.", this); return; }
        var bank = JsonUtility.FromJson<RollCallQuestionBank>(asset.text);
        if (!font && fontSource)
        {
            generatedFont = TMP_FontAsset.CreateFontAsset(fontSource);
            font = generatedFont;
        }
        if (!pencil) pencil = CreatePlaceholderSound("Pencils", .85f, .06f, 430, 0);
        if (!paper) paper = CreatePlaceholderSound("Paper", .24f, .13f, 85, 0);
        if (!chair) chair = CreatePlaceholderSound("Chair", .42f, .29f, 115, 95);
        if (!report) report = CreatePlaceholderSound("Blackout hit", .45f, .65f, 35, 54);
        if (!fluorescent) fluorescent = CreatePlaceholderSound("Fluorescent click", .14f, .17f, 52, 150);
        Vector3 hub = levels.HubEntry.position;
        Transform entry = BuildClassroom(classroomAnchor ? classroomAnchor.position : hub + Vector3.up * 100);
        if (classroomAnchor) room.rotation = classroomAnchor.rotation;
        var second = new GameObject("Classroom second spawn").transform;
        second.SetParent(entry.parent, false);
        second.localPosition = entry.localPosition + Vector3.right * 1.5f;
        levelIndex = levels.RegisterLastRollCall(this, entry, second);
        Vector3 door = entranceAnchor ? entranceAnchor.position : hub + levels.HubEntry.forward * 4f + Vector3.left * 2f;
        if (!entranceAnchor && Physics.Raycast(door + Vector3.up * .35f, Vector3.down, out var floor, 3f))
            door.y = floor.point.y;
        entrance = new GameObject("The Last Roll Call entrance").transform;
        entrance.SetPositionAndRotation(door, entranceAnchor ? entranceAnchor.rotation : Quaternion.identity);
        var sign = Block("Entrance sign", entrance, Vector3.up * 1.2f,
            new Vector3(1.3f, 2.4f, .18f), new Color(.22f, .11f, .09f));
        AddInteraction(sign, "E: Enter The Last Roll Call", () => levels.RequestLevel(levelIndex),
            () => levels.CurrentLevelIndex == -1 && !levels.IsLevelCompleted(levelIndex));
        var title = Label("Door sign", entrance, new Vector3(0, 1.6f, -.12f), .22f);
        title.text = "THE LAST\nROLL CALL";
        for (int i = 0; i < decks.Length; i++) Refill(bank.questions, i);
        allQuestions = bank.questions;
    }

    private RollCallQuestion[] allQuestions;

    private void Refill(RollCallQuestion[] bank, int tier)
    {
        var deck = decks[tier];
        foreach (var q in bank) if (q.difficulty == tier) deck.Add(q);
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        if (deck.Count > 1 && deck[^1].id == lastQuestion[tier])
            (deck[0], deck[^1]) = (deck[^1], deck[0]);
    }

    public void OnLevelEntered(int index)
    {
        if (index == levelIndex && phase != Phase.Outside) return;
        if (phase == Phase.Outside && index != levelIndex) return;
        if (flow != null) StopCoroutine(flow);
        flow = null;
        if (index != levelIndex)
        {
            Publish(Phase.Outside, ++revision, round, 0, 0, "", "", 0);
            System.Array.Clear(human, 0, human.Length);
            return;
        }
        required = WaitForPlayersState.PlayerCountOr(2);
        System.Array.Clear(human, 0, human.Length);
        round = dead = submitted = 0;
        Publish(Phase.Waiting, ++revision, round, dead, submitted, "", "", 0);
    }

    [ServerRpc(requireOwnership: false)]
    private void RequestSeat(int seat, RPCInfo info = default)
    {
        if (phase != Phase.Waiting || seat < 0 || seat > 1 || human[seat]
            || (required == 1 && (human[0] || human[1]))) return;
        foreach (var player in FindObjectsByType<PlayerController>())
        {
            if (player.owner != info.sender || player == human[0] || player == human[1]
                || Vector3.Distance(player.transform.position, seats[seat].position) > 3.6f) continue;
            human[seat] = player;
            Publish(Phase.Waiting, revision, round, dead, submitted, Owner(0), Owner(1), 0);
            if ((human[0] && human[1]) || required == 1) flow = StartCoroutine(Play());
            return;
        }
    }

    private string Owner(int i) => human[i] ? human[i].owner.ToString() : "";
    private int HumanMask => (human[0] ? 1 : 0) | (human[1] ? 2 : 0);

    [ServerRpc(requireOwnership: false)]
    private void RequestAnswer(int turn, string value, RPCInfo info = default)
    {
        if (phase != Phase.Answering || revision != turn || Time.timeAsDouble >= deadline
            || value == null || value.Length > 100) return;
        for (int i = 0; i < 2; i++)
        {
            if (!human[i] || human[i].owner != info.sender || (submitted & (1 << i)) != 0) continue;
            int match = question.Match(value);
            if (match == -2) { Ambiguous(i, revision); return; }
            answers[i] = match;
            submitted |= 1 << i;
            MarkSubmitted(revision, submitted);
            return;
        }
    }

    [ObserversRpc(runLocally: true)]
    private void Ambiguous(int seat, int turn)
    {
        if (turn != revision || LocalSlot() != seat) return;
        feedback = "Đáp án chưa rõ. Hãy viết đầy đủ hơn.";
        if (typing) input.ActivateInputField();
    }

    private IEnumerator Play()
    {
        while (true)
        {
            int tier = Mathf.Min(2, round * 3 / Mathf.Max(1, rounds));
            var deck = decks[tier];
            if (deck.Count == 0) Refill(allQuestions, tier);
            question = deck[^1];
            deck.RemoveAt(deck.Count - 1);
            lastQuestion[tier] = question.id;
            int mask = HumanMask;
            submitted = 0;
            for (int i = 0; i < 8; i++)
            {
                answers[i] = -1;
                if (((mask | dead) & (1 << i)) != 0) continue;
                int a = Random.Range(0, question.answers.Length);
                int b = Random.Range(0, question.answers.Length);
                answers[i] = i % 3 == 0 ? Mathf.Max(a, b) : i % 3 == 1 ? Mathf.Min(a, b) : a;
            }

            Publish(Phase.Writing, ++revision, round, dead, 0, Owner(0), Owner(1), 0);
            float writeSeconds = Mathf.Clamp(question.prompt.Length * .05f, 1.2f, 5f);
            WriteQuestion(revision, question.prompt, writeSeconds);
            yield return new WaitForSeconds(1.25f + writeSeconds);
            deadline = Time.timeAsDouble + answerSeconds;
            Publish(Phase.Answering, revision, round, dead, 0, Owner(0), Owner(1), answerSeconds);
            while ((submitted & mask) != mask && Time.timeAsDouble < deadline) yield return null;

            Publish(Phase.Grading, revision, round, dead, submitted, Owner(0), Owner(1), 0);
            int eliminated = RollCallQuestion.EliminatedSeats(answers, dead);
            for (int i = 0; i < 8; i++)
            {
                if ((dead & (1 << i)) != 0) continue;
                int a = answers[i];
                bool duplicate = false;
                for (int j = 0; j < i; j++)
                    if ((dead & (1 << j)) == 0 && a >= 0 && answers[j] == a) duplicate = true;
                Reveal(i, a >= 0 ? question.Display(a) : "—", duplicate);
                yield return new WaitForSeconds(duplicate ? .85f : .55f);
            }

            if (eliminated != 0)
            {
                yield return new WaitForSeconds(silenceSeconds);
                Blackout(eliminated);
                yield return new WaitForSeconds(1.05f);
                dead |= eliminated;
            }

            if ((eliminated & mask) != 0)
            {
                Publish(Phase.Retry, revision, round, dead, submitted, Owner(0), Owner(1), 0);
                yield return new WaitForSeconds(3f);
                round = dead = 0;
                continue;
            }
            if (++round >= rounds)
            {
                flow = null;
                SolvePuzzle(returnToHub: true);
                yield break;
            }
        }
    }

    private void Update()
    {
        int slot = LocalSlot();
        bool answering = slot >= 0 && phase == Phase.Answering && (submitted & (1 << slot)) == 0;
        if (hud) hud.SetActive(answering);
        if (answering)
        {
            if (!typing && Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
                SetTyping(true);
            status.text = $"Lượt {round + 1}/{rounds}   •   {Mathf.Max(0, displayDeadline - Time.unscaledTime):0}s\n"
                + (typing ? (feedback.Length == 0 ? "Enter để nộp bài" : feedback) : "Enter để viết đáp án");
        }
        if (!isServer || phase == Phase.Outside) return;
        for (int i = 0; i < 2; i++)
        {
            if (string.IsNullOrEmpty(owners[i]) || human[i]) continue;
            levels.ReturnPlayersToHub();
            return;
        }
    }

    [ObserversRpc(runLocally: true, bufferLast: true)]
    private void Publish(Phase next, int turn, int roundIndex, int outMask, int submittedMask,
        string first, string second, float seconds)
    {
        phase = next;
        revision = turn;
        round = roundIndex;
        dead = outMask;
        submitted = submittedMask;
        owners[0] = first;
        owners[1] = second;
        displayDeadline = Time.unscaledTime + seconds;
        if (next == Phase.Waiting || next == Phase.Writing || next == Phase.Outside)
        {
            draft = feedback = "";
            if (input) input.SetTextWithoutNotify("");
            board.text = next == Phase.Waiting ? "THE LAST ROLL CALL\nNhấn E ở ghế trống" : "";
            teacher.localPosition = teacherHome;
            teacher.localRotation = Quaternion.identity;
            chalk.gameObject.SetActive(false);
            for (int i = 0; i < 8; i++)
            {
                sheets[i].text = "";
                gradingCards[i].SetActive(false);
                revealedAnswers[i] = null;
            }
        }
        if (next == Phase.Retry) board.text = "LỚP HỌC BẮT ĐẦU LẠI";
        if (next == Phase.Outside)
        {
            if (blackout != null) StopCoroutine(blackout);
            if (writing != null) StopCoroutine(writing);
            roomLight.enabled = true;
            roomLight.intensity = 1.1f;
        }
        if (next != Phase.Answering) SetTyping(false);
        BackgroundMusic.SetPaused(this, next != Phase.Outside);
        if (next == Phase.Answering && pencilLoop.clip)
        {
            pencilLoop.volume = SettingsManager.Instance
                ? .22f * SettingsManager.Instance.GetVolume(SettingsVolumeChannel.Sfx) : .22f;
            pencilLoop.Play();
        }
        else pencilLoop.Stop();
        if (next == Phase.Answering)
            for (int i = 0; i < 8; i++)
                if ((outMask & (1 << i)) == 0 && (i >= 2 || string.IsNullOrEmpty(owners[i])))
                    sheets[i].text = "Đã nộp";
        UpdateLocalSeat();
        ApplySeats(outMask);
    }

    [ObserversRpc(runLocally: true)]
    private void MarkSubmitted(int turn, int mask)
    {
        if (turn != revision) return;
        submitted = mask;
        for (int i = 0; i < 2; i++)
            if ((mask & (1 << i)) != 0 && LocalSlot() != i) sheets[i].text = "Đã nộp";
        int slot = LocalSlot();
        if (slot >= 0 && (mask & (1 << slot)) != 0) SetTyping(false);
    }

    [ObserversRpc(runLocally: true)]
    private void WriteQuestion(int turn, string prompt, float seconds)
    {
        if (writing != null) StopCoroutine(writing);
        writing = StartCoroutine(WriteBoard(turn, prompt, seconds));
    }

    private IEnumerator WriteBoard(int turn, string prompt, float seconds)
    {
        PlayAt(footsteps, teacher.position);
        Vector3 target = new Vector3(1.7f, 0, 4.55f);
        float start = Time.time;
        while (Time.time - start < 1.2f && revision == turn && phase == Phase.Writing)
        {
            teacher.localPosition = Vector3.Lerp(teacherHome, target, (Time.time - start) / 1.2f);
            yield return null;
        }
        teacher.localPosition = target;
        teacher.localRotation = Quaternion.Euler(0, 180, 0);
        chalk.gameObject.SetActive(true);
        start = Time.time;
        while (Time.time - start < seconds && revision == turn && phase == Phase.Writing)
        {
            board.text = prompt.Substring(0, Mathf.Clamp((int)((Time.time - start) / seconds * prompt.Length), 0, prompt.Length));
            chalk.localPosition = new Vector3(.31f, 1.55f + Mathf.Sin(Time.time * 19f) * .045f, -.22f);
            yield return null;
        }
        chalk.gameObject.SetActive(false);
        if (revision == turn && (phase == Phase.Writing || phase == Phase.Answering))
        {
            board.text = prompt;
            teacher.localRotation = Quaternion.identity;
        }
    }

    [ObserversRpc(runLocally: true)]
    private void Reveal(int slot, string answer, bool duplicate)
    {
        var p = papers[slot];
        FaceSeat(slot);
        PlayAt(paper, p.position);
        sheets[slot].text = answer;
        var card = gradingCards[slot];
        card.SetActive(true);
        revealedAnswers[slot] = answer;
        card.transform.localPosition = new Vector3(-.84f + slot * .24f, .89f, 3.08f);
        card.transform.localRotation = Quaternion.identity;
        if (duplicate)
        {
            board.text = "TRÙNG BÀI\n" + answer;
            int first = System.Array.IndexOf(revealedAnswers, answer, 0, slot);
            if (first >= 0)
            {
                gradingCards[first].transform.localPosition = new Vector3(-.13f, .91f, 2.72f);
                card.transform.localPosition = new Vector3(.13f, .91f, 2.72f);
                card.transform.localRotation = Quaternion.Euler(0, 12f, 0);
            }
        }
    }

    [ObserversRpc(runLocally: true)]
    private void Blackout(int mask)
    {
        if (blackout != null) StopCoroutine(blackout);
        blackout = StartCoroutine(Punishment(mask));
    }

    private IEnumerator Punishment(int mask)
    {
        PlayAt(fluorescent, roomLight.transform.position);
        if (!reduceFlashing) roomLight.enabled = false;
        yield return new WaitForSeconds(.22f);
        int first = 0;
        while ((mask & (1 << first)) == 0) first++;
        FaceSeat(first);
        PlayAt(report, seats[first].position);
        if (localSeat && localSeat.ViewCamera)
        {
            shakeCamera = localSeat.ViewCamera.transform;
            shakeUntil = Time.unscaledTime + .25f;
        }
        if (!reduceFlashing) { roomLight.enabled = true; roomLight.intensity = 3f; }
        yield return new WaitForSeconds(.12f);
        roomLight.intensity = 1.1f;
        int shown = dead;
        for (int i = 0; i < 8; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            shown |= 1 << i;
            ApplySeats(shown);
            PlayAt(chair, seats[i].position);
            yield return new WaitForSeconds(.06f);
        }
    }

    private void ApplySeats(int outMask)
    {
        bool live = phase != Phase.Outside && phase != Phase.Waiting;
        int local = LocalSlot();
        for (int i = 0; i < 8; i++)
        {
            bool down = (outMask & (1 << i)) != 0;
            bool occupied = i >= 2 || live || (i < 2 && !string.IsNullOrEmpty(owners[i]));
            pupils[i].SetActive(occupied && i != local && !down);
            chairs[i].localRotation = Quaternion.Euler(down ? -65 : 0, 0, 0);
            papers[i].localPosition = down ? new Vector3(.23f, .03f, .48f) : new Vector3(.23f, .89f, .78f);
            stains[i].SetActive(down);
        }
    }

    private int LocalSlot()
    {
        if (!localSeat) return -1;
        string id = localSeat.owner.ToString();
        return owners[0] == id ? 0 : owners[1] == id ? 1 : -1;
    }

    private void UpdateLocalSeat()
    {
        if (phase == Phase.Outside)
        {
            RestoreSeatedPlayers();
            return;
        }
        foreach (var player in FindObjectsByType<PlayerController>())
        {
            string id = player.owner.ToString();
            int slot = owners[0] == id ? 0 : owners[1] == id ? 1 : -1;
            if (slot < 0 || !positioned.Add(player)) continue;
            player.TeleportTo(seats[slot].position + Vector3.down * .48f, seats[slot].rotation);
            foreach (var renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                hiddenStandingModels.Add(renderer);
            }
            if (player.isOwner)
            {
                localSeat = player;
                player.SetChessControl(true, false);
                if (player.TryGetComponent(out CharacterController collider) && collider.enabled)
                {
                    seatedCollider = collider;
                    collider.enabled = false;
                }
                if (!hud) BuildHud();
            }
        }
    }

    private void RestoreSeatedPlayers()
    {
        foreach (var renderer in hiddenStandingModels)
            if (renderer) renderer.forceRenderingOff = false;
        hiddenStandingModels.Clear();
        positioned.Clear();
        if (seatedCollider) seatedCollider.enabled = true;
        seatedCollider = null;
        if (localSeat) localSeat.SetChessControl(false, false);
        localSeat = null;
    }

    private void FaceSeat(int slot)
    {
        Vector3 direction = teacher.position - seats[slot].position;
        direction.y = 0;
        if (direction.sqrMagnitude > .001f) teacher.rotation = Quaternion.LookRotation(direction);
    }

    private void LateUpdate()
    {
        if (!shakeCamera) return;
        shakeCamera.localPosition -= shakeOffset;
        shakeOffset = Time.unscaledTime < shakeUntil ? Random.insideUnitSphere * shake : Vector3.zero;
        shakeCamera.localPosition += shakeOffset;
        if (shakeOffset == Vector3.zero) shakeCamera = null;
    }

    private void SetTyping(bool value)
    {
        if (typing == value) return;
        typing = value;
        if (value) typingOpenedFrame = Time.frameCount;
        Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = value;
        if (localSeat) localSeat.SetChessControl(true, value);
        input.gameObject.SetActive(value);
        if (value) input.ActivateInputField();
        else input.DeactivateInputField();
    }

    private void BuildHud()
    {
        if (!FindAnyObjectByType<EventSystem>())
            new GameObject("Roll Call Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
        hud = new GameObject("Roll Call HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = hud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = hud.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        var panel = Widget("Paper HUD", hud.transform, new Vector2(0, 94), new Vector2(470, 145));
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0);
        panel.anchoredPosition = new Vector2(0, 94);
        panel.gameObject.AddComponent<Image>().color = new Color(.08f, .09f, .085f, .95f);
        status = Widget("Status", panel, new Vector2(0, 37), new Vector2(450, 65)).gameObject.AddComponent<TextMeshProUGUI>();
        ApplyHudFont(status);
        var field = Widget("Answer input", panel, new Vector2(0, -30), new Vector2(430, 38));
        field.gameObject.AddComponent<Image>().color = new Color(.23f, .24f, .22f);
        var contents = Widget("Text viewport", field, Vector2.zero, new Vector2(407, 34));
        contents.gameObject.AddComponent<RectMask2D>();
        var text = Widget("Answer", contents, Vector2.zero, new Vector2(407, 34)).gameObject.AddComponent<TextMeshProUGUI>();
        ApplyHudFont(text);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        input = field.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = contents;
        input.textComponent = text;
        input.characterLimit = 100;
        input.customCaretColor = true;
        input.caretColor = Color.white;
        input.onValueChanged.AddListener(value =>
        {
            draft = value;
            int slot = LocalSlot();
            if (slot >= 0) sheets[slot].text = value;
        });
        input.onSubmit.AddListener(_ =>
        {
            if (Time.frameCount > typingOpenedFrame) RequestAnswer(revision, draft);
        });
        field.gameObject.SetActive(false);
        hud.SetActive(false);
    }

    private void ApplyHudFont(TextMeshProUGUI text)
    {
        if (font) text.font = font;
        text.fontSize = 19;
        text.alignment = TextAlignmentOptions.Center;
        text.richText = false;
    }

    private static RectTransform Widget(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private Transform BuildClassroom(Vector3 position)
    {
        room = new GameObject("The Last Roll Call — Placeholder Classroom").transform;
        room.position = position;
        Color wall = new(.19f, .24f, .23f), wood = new(.29f, .16f, .09f), dark = new(.10f, .11f, .12f);
        Block("Floor", room, new Vector3(0, -.15f, 0), new Vector3(9, .3f, 12), dark);
        Block("Ceiling", room, new Vector3(0, 3.3f, 0), new Vector3(9, .2f, 12), dark);
        Block("Rear wall", room, new Vector3(0, 1.6f, -6), new Vector3(9, 3.4f, .25f), wall);
        Block("Front wall", room, new Vector3(0, 1.6f, 6), new Vector3(9, 3.4f, .25f), wall);
        foreach (int x in new[] { -4, 4 })
            Block("Side wall", room, new Vector3(x, 1.6f, 0), new Vector3(.24f, 3.4f, 12), wall);
        Block("Chalkboard", room, new Vector3(0, 1.9f, 5.79f), new Vector3(6.5f, 1.85f, .14f), new Color(.035f, .075f, .06f));
        Block("Teacher desk", room, new Vector3(0, .43f, 2.92f), new Vector3(2.2f, .86f, .85f), wood);
        board = Label("Question", room, new Vector3(0, 1.92f, 5.68f), .37f);
        board.rectTransform.sizeDelta = new Vector2(6.2f, 1.75f);
        teacherHome = new Vector3(-2, 0, 3.7f);
        teacher = new GameObject("Teacher anchor").transform;
        teacher.SetParent(room, false);
        teacher.localPosition = teacherHome;
        Model(teacherModel, teacher, true);
        var chalkModel = Block("Chalk", teacher, new Vector3(.31f, 1.55f, -.22f),
            new Vector3(.028f, .028f, .13f), new Color(.87f, .85f, .76f));
        Destroy(chalkModel.GetComponent<Collider>());
        chalk = chalkModel.transform;
        chalkModel.SetActive(false);
        Block("Fluorescent fixture", room, new Vector3(0, 3.14f, .6f), new Vector3(3, .1f, .22f), new Color(.68f, .73f, .61f));
        roomLight = new GameObject("Fluorescent light").AddComponent<Light>();
        roomLight.transform.SetParent(room, false);
        roomLight.transform.localPosition = new Vector3(0, 3, .6f);
        roomLight.range = 14;
        roomLight.intensity = 1.1f;
        roomLight.color = new Color(.81f, .93f, .84f);
        pencilLoop = roomLight.gameObject.AddComponent<AudioSource>();
        pencilLoop.playOnAwake = false;
        pencilLoop.loop = true;
        pencilLoop.clip = pencil;
        pencilLoop.spatialBlend = 1;
        pencilLoop.volume = .22f;
        for (int i = 0; i < 8; i++)
        {
            int slot = i;
            var station = new GameObject($"Desk {i + 1}").transform;
            station.SetParent(room, false);
            station.localPosition = new Vector3(i % 4 * 1.8f - 2.7f, 0, i < 4 ? -2 : .65f);
            seats[i] = station;
            var furniture = new GameObject("Desk model anchor").transform;
            furniture.SetParent(station, false);
            if (deskModel) Instantiate(deskModel, furniture);
            else
            {
                Block("Desktop", furniture, new Vector3(0, .83f, .8f), new Vector3(1.2f, .1f, .75f), wood);
                foreach (int x in new[] { -1, 1 })
                    Block("Desk leg", furniture, new Vector3(x * .46f, .38f, .8f), new Vector3(.08f, .76f, .55f), dark);
            }
            chairs[i] = new GameObject("Chair model anchor").transform;
            chairs[i].SetParent(station, false);
            if (chairModel) Instantiate(chairModel, chairs[i]);
            else
            {
                Block("Chair seat", chairs[i], new Vector3(0, .43f, 0), new Vector3(.54f, .09f, .51f), wood);
                Block("Chair back", chairs[i], new Vector3(0, .69f, -.23f), new Vector3(.54f, .47f, .08f), wood);
                Block("Chair legs", chairs[i], new Vector3(0, .2f, 0), new Vector3(.35f, .4f, .36f), dark);
            }
            pupils[i] = new GameObject("Student model anchor");
            pupils[i].transform.SetParent(station, false);
            Model(studentModel, pupils[i].transform, false);
            pupils[i].SetActive(i >= 2);
            papers[i] = new GameObject("Paper model anchor").transform;
            papers[i].SetParent(station, false);
            papers[i].localPosition = new Vector3(.23f, .89f, .78f);
            if (paperModel) Instantiate(paperModel, papers[i]);
            else
            {
                var page = Block("Paper", papers[i], Vector3.zero, new Vector3(.36f, .012f, .31f), new Color(.83f, .78f, .66f));
                Destroy(page.GetComponent<Collider>());
            }
            sheets[i] = Label("Answer", papers[i], Vector3.up * .012f, .055f);
            sheets[i].rectTransform.sizeDelta = new Vector2(.34f, .29f);
            sheets[i].color = new Color(.14f, .11f, .09f);
            sheets[i].transform.localRotation = Quaternion.Euler(90, 0, 0);
            gradingCards[i] = Block("Grading paper", room, Vector3.zero,
                new Vector3(.21f, .014f, .26f), new Color(.81f, .77f, .66f));
            Destroy(gradingCards[i].GetComponent<Collider>());
            gradingCards[i].SetActive(false);
            stains[i] = Block("Red ink", station, new Vector3(.2f, .005f, .45f), new Vector3(.44f, .006f, .24f), new Color(.36f, .025f, .024f));
            Destroy(stains[i].GetComponent<Collider>());
            stains[i].SetActive(false);
            if (i < 2)
            {
                var seatTarget = new GameObject("Seat interaction");
                seatTarget.transform.SetParent(station, false);
                seatTarget.transform.localPosition = Vector3.up * .63f;
                seatTarget.AddComponent<BoxCollider>().size = new Vector3(.66f, .8f, .64f);
                AddInteraction(seatTarget, "E: Ngồi vào bàn", () => RequestSeat(slot),
                    () => phase == Phase.Waiting && string.IsNullOrEmpty(owners[slot]) && LocalSlot() < 0);
            }
        }
        var entry = new GameObject("Classroom spawn").transform;
        entry.SetParent(room, false);
        entry.localPosition = new Vector3(-1.6f, 1.45f, -4.6f);
        return entry;
    }

    private void Model(GameObject prefab, Transform anchor, bool standing)
    {
        if (prefab) { Instantiate(prefab, anchor); return; }
        Color cloth = standing ? new Color(.18f, .17f, .14f) : new Color(.22f, .29f, .34f);
        Color skin = new(.69f, .58f, .44f);
        float y = standing ? 1.28f : .79f;
        Block("Coat", anchor, new Vector3(0, y, 0), new Vector3(.48f, .53f, .28f), cloth);
        Block("Head", anchor, new Vector3(0, y + .43f, 0), new Vector3(.29f, .32f, .27f), skin);
        Block("Hair", anchor, new Vector3(0, y + .57f, 0), new Vector3(.31f, .10f, .29f), new Color(.13f, .11f, .10f));
        foreach (int x in new[] { -1, 1 })
        {
            Block("Sleeve", anchor, new Vector3(x * .3f, y - .07f, standing ? 0 : .15f), new Vector3(.13f, .34f, .15f), cloth);
            Block("Trouser leg", anchor, new Vector3(x * .13f, standing ? .48f : .28f, standing ? 0 : .20f),
                new Vector3(.17f, standing ? .94f : .43f, .21f), cloth);
        }
        foreach (var collider in anchor.GetComponentsInChildren<Collider>()) Destroy(collider);
    }

    private static GameObject Block(string label, Transform parent, Vector3 at, Vector3 size, Color color)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = label;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = at;
        obj.transform.localScale = size;
        var tint = new MaterialPropertyBlock();
        tint.SetColor("_BaseColor", color);
        tint.SetColor("_Color", color);
        obj.GetComponent<Renderer>().SetPropertyBlock(tint);
        return obj;
    }

    private TextMeshPro Label(string label, Transform parent, Vector3 at, float size)
    {
        var text = new GameObject(label).AddComponent<TextMeshPro>();
        text.transform.SetParent(parent, false);
        text.transform.localPosition = at;
        text.rectTransform.sizeDelta = new Vector2(1.4f, .8f);
        if (font) text.font = font;
        text.fontSize = size * 10;
        text.alignment = TextAlignmentOptions.Center;
        text.richText = false;
        return text;
    }

    private static void AddInteraction(GameObject obj, string prompt, System.Action action, System.Func<bool> available)
    {
        obj.layer = 6;
        var interaction = obj.AddComponent<RollCallInteractable>();
        interaction.InteractionPrompt = prompt;
        interaction.action = action;
        interaction.available = available;
    }

    private static void PlayAt(AudioClip clip, Vector3 position)
    {
        if (clip) AudioSource.PlayClipAtPoint(clip, position,
            SettingsManager.Instance ? SettingsManager.Instance.GetVolume(SettingsVolumeChannel.Sfx) : 1f);
    }

    private AudioClip CreatePlaceholderSound(string name, float seconds, float gain, float decay, float tone)
    {
        const int rate = 22050;
        var samples = new float[Mathf.CeilToInt(rate * seconds)];
        var noise = new System.Random(2401);
        float filtered = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / rate;
            filtered = filtered * .81f + ((float)noise.NextDouble() * 2f - 1f) * .19f;
            float wave = tone > 0 ? Mathf.Sin(t * tone * 2f * Mathf.PI) * .29f : 0;
            float envelope = Mathf.Exp(-t * decay * .12f) * Mathf.Min(1, t * 1100);
            if (tone == 0 && seconds > .5f)
                envelope = Mathf.Sin(t * 16f) * Mathf.Sin(t * 16f) * Mathf.Sin(Mathf.PI * t / seconds);
            samples[i] = (filtered + wave) * gain * envelope;
        }
        var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        generatedClips.Add(clip);
        return clip;
    }

    protected override void OnDestroy()
    {
        BackgroundMusic.SetPaused(this, false);
        SetTyping(false);
        RestoreSeatedPlayers();
        if (room) Destroy(room.gameObject);
        if (entrance) Destroy(entrance.gameObject);
        if (hud) Destroy(hud);
        if (generatedFont) Destroy(generatedFont);
        foreach (var clip in generatedClips) Destroy(clip);
        base.OnDestroy();
    }
}
