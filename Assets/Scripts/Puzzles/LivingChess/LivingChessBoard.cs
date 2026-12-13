using System;
using System.Collections;
using System.Collections.Generic;
using Divided.Chess;
using UnityEngine;

public sealed class LivingChessBoard : MonoBehaviour
{
    [Header("Grid in the imported model's coordinates")]
    public Transform grid;
    public Vector3 a1 = new Vector3(.21f, 0, .21f);
    public Vector3 fileStep = new Vector3(-.06f, 0, 0);
    public Vector3 rankStep = new Vector3(0, 0, -.06f);
    public bool giant;
    [Header("Glowing move markers")]
    public Material legalMoveGlow, enemyMoveGlow, destinationGlow;
    [Range(1, 10)] public float markerGlowIntensity = 4;
    [Header("Lift height measured in board squares")]
    [Min(.1f)] public float captureLiftHeight = 1.15f;
    [Min(.1f)] public float knightLiftHeight = 2.2f;
    [Header("Optional custom effects and sounds")]
    public AudioClip stoneDrag, stoneCreak, attackWhoosh, stoneImpact, stoneShatter;
    public ParticleSystem impactPrefab;
    [Header("Surface effects")]
    public bool dragDustEnabled = true;
    public bool temporaryCracksEnabled = true;
    [Min(1)] public float crackLifetime = 8f;
    private LivingChessSurfaceEffects surfaceEffects;
    private LivingChessSurfaceEffects SurfaceEffects
    {
        get
        {
            if (surfaceEffects == null)
            {
                surfaceEffects = gameObject.AddComponent<LivingChessSurfaceEffects>();
                surfaceEffects.Initialize(this);
            }
            return surfaceEffects;
        }
    }
    [Range(0, 1)] public float effectsVolume = .8f;
    private sealed class Piece
    {
        public Transform root;
        public Vector3 startPosition;
        public Quaternion startRotation;
        public char initialType;
        public int startSquare;
        public Outline[] outlines;
    }
    private readonly List<Piece> originals = new List<Piece>();
    private readonly List<GameObject> temporary = new List<GameObject>();
    private readonly Dictionary<int, Piece> pieces = new Dictionary<int, Piece>();
    private readonly Dictionary<char, Piece> templates = new Dictionary<char, Piece>();
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Mesh> bakedMeshes = new List<Mesh>();
    private Transform[] markers;
    private Renderer[] markerRenderers;
    private Transform beam, representative;
    private GameObject representativeModel;
    private int localProtected = 12;
    private string displayedHistory;
    private AudioSource movementAudio, hitAudio;
    private LivingChessPlayerView audioPlayerView;
    private void LateUpdate() { UpdateLocalAudio(); }
    private void UpdateLocalAudio()
    {
        var puzzle = LivingChessPuzzleManager.Instance;
        if (audioPlayerView == null && puzzle != null) audioPlayerView = puzzle.GetComponent<LivingChessPlayerView>();
        var player = audioPlayerView != null ? audioPlayerView.LocalPlayer : null;
        bool audible = puzzle != null && puzzle.Active
            && (puzzle.levels == null || puzzle.levels.CurrentLevelIndex == puzzle.levelIndex)
            && ((this == puzzle.smallBoard && puzzle.IsOperator(player)) || (this == puzzle.largeBoard && puzzle.IsPawn(player)));
        if (movementAudio != null) movementAudio.mute = !audible;
        if (hitAudio != null) hitAudio.mute = !audible;
    }
    private Material impactMaterial, miniatureMaterial;
    private Mesh fragmentMesh;
    public event Action<Vector3, float, bool> Impact;
    public event Action ProtectedCaptureThreat;
    public float CellSize => grid == null ? 1 : grid.TransformVector(fileStep).magnitude;
    public Vector3 Normal => grid.TransformDirection(Vector3.Cross(fileStep, rankStep)).normalized;
    // Imported grid axes can be mirrored: always choose the upward normal.
    public Vector3 Up => Vector3.Dot(Normal, Vector3.up) < 0 ? -Normal : Normal;
    public Vector3 Forward => grid.TransformVector(rankStep).normalized;
    public Vector3 Center => Square(27) + grid.TransformVector(fileStep + rankStep) * .5f;
    public Vector3 PawnPosition => representative != null ? representative.position : Square(Mathf.Max(0, localProtected));
    public Quaternion Facing => Quaternion.LookRotation(Forward, Up);
    public Vector3 Square(int index) => grid.TransformPoint(a1 + fileStep * (index % 8) + rankStep * (index / 8));

    public bool Initialize()
    {
        if (markers != null) return true;
        if (grid == null) { Debug.LogError("Living chess: assign Grid.", this); return false; }
        var initial = ChessPosition.Initial();
        foreach (Transform child in grid)
        {
            int square = NearestSquare(child.position);
            if (square < 0 || initial.Board[square] == '\0' || (child.position - Square(square)).magnitude > CellSize * .28f) continue;
            if (child.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
            if (pieces.ContainsKey(square)) { Debug.LogError("Duplicate chess model at " + ChessMove.Square(square), this); return false; }
            var piece = new Piece { root = child, startPosition = child.localPosition, startRotation = child.localRotation,
                initialType = initial.Board[square], startSquare = square };
            foreach (var col in child.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            var outlineList = new List<Outline>();
            foreach (var renderer in child.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
                var outline = renderer.GetComponent<Outline>();
                if (outline == null) outline = renderer.gameObject.AddComponent<Outline>();
                outline.OutlineMode = Outline.Mode.OutlineAll; outline.OutlineColor = Color.yellow;
                outline.OutlineWidth = 3; outline.enabled = false; outlineList.Add(outline);
            }
            piece.outlines = outlineList.ToArray(); originals.Add(piece); pieces.Add(square, piece);
            if (!templates.ContainsKey(piece.initialType)) templates.Add(piece.initialType, piece);
        }
        if (originals.Count != 32) { Debug.LogError("Living chess expected 32 separate pieces; found " + originals.Count, this); return false; }
        representative = pieces[12].root;
        markers = new Transform[64]; markerRenderers = new Renderer[64];
        if (legalMoveGlow == null) legalMoveGlow = Resources.Load<Material>("ChessLegalMoveGlow");
        if (enemyMoveGlow == null) enemyMoveGlow = Resources.Load<Material>("ChessEnemyMoveGlow");
        if (destinationGlow == null) destinationGlow = Resources.Load<Material>("ChessDestinationGlow");
        legalMoveGlow = PrepareGlow(legalMoveGlow);
        enemyMoveGlow = PrepareGlow(enemyMoveGlow);
        destinationGlow = PrepareGlow(destinationGlow);
        Material green = legalMoveGlow != null ? legalMoveGlow : MakeMaterial(new Color(.12f, .85f, .45f));
        for (int i = 0; i < 64; i++)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "Chess square " + ChessMove.Square(i); marker.layer = 2;
            Destroy(marker.GetComponent<Collider>());
            marker.transform.SetParent(transform, true);
            marker.transform.SetPositionAndRotation(Square(i) + Up * CellSize * .012f, grid.rotation);
            marker.transform.localScale = Vector3.one;
            marker.transform.rotation = Quaternion.LookRotation(Forward, Up);
            marker.transform.localScale = new Vector3(CellSize * .88f, CellSize * .012f, CellSize * .88f);
            // Parent roots have non-unit scale; preserve dimensions in world units.
            SetWorldScale(marker.transform, new Vector3(CellSize * .88f, CellSize * .012f, CellSize * .88f));
            markers[i] = marker.transform; markerRenderers[i] = marker.GetComponent<Renderer>();
            markerRenderers[i].sharedMaterial = green; marker.SetActive(false);
        }
        beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder).transform;
        beam.name = "Proposed destination beacon"; beam.gameObject.layer = 2;
        Destroy(beam.GetComponent<Collider>()); beam.SetParent(transform, true);
        beam.GetComponent<Renderer>().sharedMaterial = destinationGlow != null ? destinationGlow : MakeMaterial(new Color(1, .65f, .08f));
        beam.gameObject.SetActive(false);
        var movementEmitter = new GameObject("Moving stone audio"); movementEmitter.transform.SetParent(transform, false);
        var impactEmitter = new GameObject("Stone impact audio"); impactEmitter.transform.SetParent(transform, false);
        movementAudio = movementEmitter.AddComponent<AudioSource>(); movementAudio.playOnAwake = false; movementAudio.loop = true;
        hitAudio = impactEmitter.AddComponent<AudioSource>(); hitAudio.playOnAwake = false;
        foreach (var audio in new[] { movementAudio, hitAudio })
        {
            audio.spatialBlend = 1;
            audio.minDistance = giant ? CellSize : Mathf.Max(1f, CellSize);
            audio.maxDistance = giant ? CellSize * 14 : Mathf.Max(8f, CellSize * 14);
            audio.rolloffMode = AudioRolloffMode.Linear; audio.dopplerLevel = 0;
            audio.transform.position = Center;
        }
        UpdateLocalAudio();
        return true;
    }
    private int NearestSquare(Vector3 point)
    {
        Vector3 local = grid.InverseTransformPoint(point) - a1;
        int x = Mathf.RoundToInt(Vector3.Dot(local, fileStep) / fileStep.sqrMagnitude);
        int y = Mathf.RoundToInt(Vector3.Dot(local, rankStep) / rankStep.sqrMagnitude);
        return x < 0 || x > 7 || y < 0 || y > 7 ? -1 : y * 8 + x;
    }
    public int PickSquare(Ray ray)
    {
        var plane = new Plane(Up, Square(0));
        return plane.Raycast(ray, out float distance) && distance > 0 ? NearestSquare(ray.GetPoint(distance)) : -1;
    }
    public Material MakeMaterial(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        var material = new Material(shader); material.color = color;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        materials.Add(material); return material;
    }
    private Material PrepareGlow(Material template)
    {
        if (template == null) return null;
        // Property blocks change emission colors, but cannot enable shader keywords.
        // Keep a per-board instance so the keyword stays enabled without editing shared assets at runtime.
        var material = new Material(template);
        material.name = template.name + (giant ? " (large board)" : " (small board)");
        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        materials.Add(material);
        return material;
    }
    public static void SetWorldScale(Transform target, Vector3 scale)
    {
        Vector3 parent = target.parent == null ? Vector3.one : target.parent.lossyScale;
        target.localScale = new Vector3(scale.x / Mathf.Abs(parent.x), scale.y / Mathf.Abs(parent.y), scale.z / Mathf.Abs(parent.z));
    }
    public void ResetBoard()
    {
        if (surfaceEffects != null) surfaceEffects.Clear();
        StopAllCoroutines(); if (movementAudio != null) movementAudio.Stop();
        foreach (var item in temporary) if (item != null) Destroy(item);
        temporary.Clear(); representativeModel = null; localProtected = 12; pieces.Clear();
        foreach (var mesh in bakedMeshes) if (mesh != null) Destroy(mesh);
        bakedMeshes.Clear(); displayedHistory = "";
        foreach (var piece in originals)
        {
            piece.root.localPosition = piece.startPosition; piece.root.localRotation = piece.startRotation;
            piece.root.gameObject.SetActive(true); pieces[piece.startSquare] = piece;
            SetRenderers(piece.root, true);
            foreach (var outline in piece.outlines) if (outline != null) outline.enabled = false;
        }
        representative = pieces[12].root;
        if (giant) SetRenderers(representative, false);
        ClearMarks();
    }
    private static void SetRenderers(Transform root, bool visible)
    { foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible; }
    private PlayerController displayedPawn;
    public void Restore(string history, PlayerController pawnPlayer)
    {
        if (!Initialize()) return;
        history = history ?? "";
        if (displayedHistory == history && displayedPawn == pawnPlayer)
        {
            if (!giant && pawnPlayer != null && representativeModel == null && localProtected >= 0) CreatePlayerMiniature(pawnPlayer);
            return;
        }
        ResetBoard(); var match = new LivingChessMatch();
        foreach (string uci in (history ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (uci.StartsWith("!", System.StringComparison.Ordinal))
            {
                string attack = uci.Substring(1);
                if (!match.TryFind(attack, out var repelled) || !match.Repel(attack)) break;
                RemoveRepelledPiece(repelled.From, false);
                continue;
            }
            if (!match.TryFind(uci, out var move)) break;
            FinishMove(match.Position, move); match.Play(uci);
        }
        localProtected = match.ProtectedSquare;
        displayedHistory = history; displayedPawn = pawnPlayer;
        if (!giant && pawnPlayer != null && localProtected >= 0) CreatePlayerMiniature(pawnPlayer);
    }
    private void CreatePlayerMiniature(PlayerController player)
    {
        if (representative == null || representativeModel != null) return;
        SetRenderers(representative, false);
        representativeModel = new GameObject("Your partner - protected pawn");
        temporary.Add(representativeModel);
        representativeModel.transform.SetPositionAndRotation(representative.position, Facing);
        bool hasMesh = false; Bounds bounds = new Bounds();
        foreach (var source in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (source.sharedMesh == null) continue;
            var mesh = new Mesh(); source.BakeMesh(mesh); bakedMeshes.Add(mesh);
            var child = new GameObject(source.name); child.transform.SetParent(representativeModel.transform, false);
            child.transform.localPosition = player.transform.InverseTransformPoint(source.transform.position);
            child.transform.localRotation = Quaternion.Inverse(player.transform.rotation) * source.transform.rotation;
            child.transform.localScale = source.transform.lossyScale / Mathf.Max(.0001f, player.transform.lossyScale.x);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>(); renderer.sharedMaterials = source.sharedMaterials;
            if (hasMesh) bounds.Encapsulate(renderer.bounds); else { bounds = renderer.bounds; hasMesh = true; }
        }
        if (!hasMesh)
        {
            Destroy(representativeModel); representativeModel = null; SetRenderers(representative, true); return;
        }
        float scale = CellSize * .95f / Mathf.Max(.01f, bounds.size.y);
        representativeModel.transform.localScale = Vector3.one * scale;
        representativeModel.transform.SetParent(representative, true);
        // BakeMesh keeps the character's foot origin. Keep that origin on the square.
        representativeModel.transform.localPosition = Vector3.zero;
        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(ring.GetComponent<Collider>());
        ring.name = "Protected player gold base"; ring.transform.SetParent(representative, true);
        ring.transform.position = representative.position + Up * CellSize * .02f;
        ring.transform.rotation = Quaternion.FromToRotation(Vector3.up, Up);
        SetWorldScale(ring.transform, new Vector3(CellSize * .5f, CellSize * .02f, CellSize * .5f));
        if (miniatureMaterial == null) miniatureMaterial = MakeMaterial(new Color(1, .72f, .12f));
        ring.GetComponent<Renderer>().sharedMaterial = miniatureMaterial; temporary.Add(ring);
    }
    public void MarkSelection(int selected, List<ChessMove> legal)
    {
        ClearMarks();
        if (selected < 0) return;
        Mark(selected, Color.cyan);
        foreach (var move in legal) if (move.From == selected) Mark(move.To, new Color(.15f, .85f, .45f));
        if (pieces.TryGetValue(selected, out var piece))
            foreach (var outline in piece.outlines) if (outline != null) outline.enabled = true;
    }
    public void MarkProposal(int from, int to, bool enemy = false)
    {
        ClearMarks(); Mark(from, enemy ? new Color(.75f, .35f, .8f) : Color.cyan, enemy ? enemyMoveGlow : legalMoveGlow);
        Color destinationColor = enemy ? new Color(1, .15f, .15f) : new Color(1, .75f, .12f);
        Mark(to, destinationColor, enemy ? enemyMoveGlow : destinationGlow);
        if (giant && beam != null)
        {
            beam.gameObject.SetActive(true); beam.position = Square(to) + Up * CellSize * .6f;
            beam.rotation = Quaternion.FromToRotation(Vector3.up, Up);
            SetWorldScale(beam, new Vector3(CellSize * .06f, CellSize * .6f, CellSize * .06f));
            var renderer = beam.GetComponent<Renderer>();
            renderer.sharedMaterial = enemy ? enemyMoveGlow : destinationGlow;
            var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor", destinationColor);
            block.SetColor("_EmissionColor", destinationColor * markerGlowIntensity); renderer.SetPropertyBlock(block);
        }
    }
    private void Mark(int square, Color color, Material glow = null)
    {
        if (markers == null || square < 0 || square > 63) return;
        markers[square].gameObject.SetActive(true);
        if (glow != null || legalMoveGlow != null) markerRenderers[square].sharedMaterial = glow != null ? glow : legalMoveGlow;
        // Property blocks avoid allocating a material each time a move is selected.
        var block = new MaterialPropertyBlock(); block.SetColor("_BaseColor", color); block.SetColor("_Color", color);
        block.SetColor("_EmissionColor", color * markerGlowIntensity);
        markerRenderers[square].SetPropertyBlock(block);
    }
    public void ClearMarks()
    {
        if (markers != null) foreach (var marker in markers) marker.gameObject.SetActive(false);
        if (beam != null) beam.gameObject.SetActive(false);
        foreach (var p in pieces.Values) if (p.outlines != null) foreach (var o in p.outlines) if (o != null) o.enabled = false;
    }
    public void Animate(ChessPosition before, ChessMove move, float slide, float lift, float travel, float slam, float settle)
    { StopAllCoroutines(); if (surfaceEffects != null) surfaceEffects.EndDrag(); StartCoroutine(Motion(before, move, slide, lift, travel, slam, settle)); }
    private IEnumerator Motion(ChessPosition before, ChessMove move, float slide, float lift, float travel, float slam, float settle)
    {
        if (!pieces.TryGetValue(move.From, out var piece)) yield break;
        int victim = LivingChessMatch.CapturedSquare(before, move);
        bool capture = victim >= 0, knight = char.ToLowerInvariant(before.Board[move.From]) == 'n';
        Vector3 start = piece.root.position, end = Square(move.To);
        if (char.ToLowerInvariant(before.Board[move.From]) == 'k' && Math.Abs(move.To - move.From) == 2)
        {
            int rookFrom = move.To > move.From ? move.From + 3 : move.From - 4;
            int rookTo = move.To > move.From ? move.From + 1 : move.From - 1;
            if (pieces.TryGetValue(rookFrom, out var rook)) StartCoroutine(CastlingRook(rook.root, Square(rookTo), slide));
        }
        MarkProposal(move.From, move.To, !before.WhiteToMove);
        if (capture)
        {
            if (victim == localProtected) ProtectedCaptureThreat?.Invoke();
            Sound(stoneCreak, start);
            float height = CellSize * (knight ? knightLiftHeight : captureLiftHeight);
            yield return MoveSegment(piece.root, start, start + Up * height, lift);
            Sound(attackWhoosh, start);
            Vector3 highEnd = end + Up * height;
            yield return Travel(piece.root, piece.root.position, highEnd, travel, knight);
            yield return MoveSegment(piece.root, highEnd, end, slam, true);
            if (pieces.TryGetValue(victim, out var killed)) killed.root.gameObject.SetActive(false);
            Sound(stoneImpact, end); Sound(stoneShatter, end); Burst(end);
            SurfaceEffects.CreateCrack(end);
            if (victim == localProtected) SurfaceEffects.CreateFakeBlood(end);
            Impact?.Invoke(end, giant ? 1 : .08f, victim == localProtected);
            yield return new WaitForSecondsRealtime(settle);
        }
        else if (knight)
        {
            Sound(stoneCreak, start);
            yield return MoveSegment(piece.root, start, start + Up * CellSize * knightLiftHeight, slide * .2f);
            yield return Travel(piece.root, piece.root.position, end + Up * CellSize * knightLiftHeight, slide * .6f, true);
            yield return MoveSegment(piece.root, piece.root.position, end, slide * .2f, true);
            Impact?.Invoke(end, giant ? .35f : .03f, false);
        }
        else
        {
            movementAudio.transform.position = start; movementAudio.clip = stoneDrag;
            movementAudio.volume = Volume; if (stoneDrag != null) movementAudio.Play();
            SurfaceEffects.BeginDrag(piece.root);
            yield return Travel(piece.root, start, end, slide, false);
            SurfaceEffects.EndDrag();
            movementAudio.Stop();
        }
        FinishMove(before, move);
        displayedHistory = string.IsNullOrEmpty(displayedHistory) ? move.Uci : displayedHistory + " " + move.Uci;
        ClearMarks();
    }
    private IEnumerator Travel(Transform target, Vector3 start, Vector3 end, float seconds, bool knight)
    {
        if (knight)
        {
            Vector3 delta = end - start;
            Vector3 corner = Mathf.Abs(Vector3.Dot(delta, grid.TransformVector(fileStep).normalized)) > Mathf.Abs(Vector3.Dot(delta, Forward))
                ? start + Vector3.Project(delta, grid.TransformVector(fileStep).normalized)
                : start + Vector3.Project(delta, Forward);
            yield return MoveSegment(target, start, corner, seconds * .65f);
            yield return MoveSegment(target, corner, end, seconds * .35f);
        }
        else yield return MoveSegment(target, start, end, seconds);
    }
    private IEnumerator CastlingRook(Transform rook, Vector3 end, float seconds)
    {
        Vector3 start = rook.position; float time = 0;
        while (time < seconds)
        {
            time += Time.unscaledDeltaTime; float t = Mathf.Clamp01(time / Mathf.Max(.01f, seconds));
            rook.position = Vector3.Lerp(start, end, t) + Up * Mathf.Sin(t * Mathf.PI) * CellSize * knightLiftHeight;
            yield return null;
        }
        rook.position = end;
    }
    private IEnumerator MoveSegment(Transform target, Vector3 start, Vector3 end, float seconds, bool accelerating = false)
    {
        float time = 0;
        while (time < seconds)
        {
            time += Time.unscaledDeltaTime; float t = Mathf.Clamp01(time / Mathf.Max(.01f, seconds));
            target.position = Vector3.Lerp(start, end, accelerating ? t * t : Mathf.SmoothStep(0, 1, t));
            if (movementAudio != null && movementAudio.isPlaying) movementAudio.transform.position = target.position;
            yield return null;
        }
        target.position = end;
    }
    private void FinishMove(ChessPosition before, ChessMove move)
    {
        if (!pieces.TryGetValue(move.From, out var piece)) return;
        int victim = LivingChessMatch.CapturedSquare(before, move);
        if (victim >= 0 && pieces.TryGetValue(victim, out var killed)) { killed.root.gameObject.SetActive(false); pieces.Remove(victim); }
        pieces.Remove(move.From); pieces[move.To] = piece; piece.root.position = Square(move.To);
        if (localProtected == victim) localProtected = -1;
        else if (localProtected == move.From) localProtected = move.To;
        if (char.ToLowerInvariant(before.Board[move.From]) == 'k' && Math.Abs(move.To - move.From) == 2)
        {
            int from = move.To > move.From ? move.From + 3 : move.From - 4;
            int to = move.To > move.From ? move.From + 1 : move.From - 1;
            if (pieces.TryGetValue(from, out var rook)) { pieces.Remove(from); pieces[to] = rook; rook.root.position = Square(to); }
        }
        if (move.Promotion != '\0' && move.To != localProtected)
        {
            char type = before.WhiteToMove ? char.ToUpperInvariant(move.Promotion) : move.Promotion;
            if (templates.TryGetValue(type, out var template))
            {
                var clone = Instantiate(template.root.gameObject, piece.root.parent);
                temporary.Add(clone); clone.name = "Promoted " + type;
                clone.transform.position = Square(move.To); clone.SetActive(true); SetRenderers(clone.transform, true);
                foreach (var col in clone.GetComponentsInChildren<Collider>(true)) col.enabled = false;
                foreach (var outline in clone.GetComponentsInChildren<Outline>(true)) outline.enabled = false;
                piece.root.gameObject.SetActive(false);
                pieces[move.To] = new Piece { root = clone.transform, outlines = clone.GetComponentsInChildren<Outline>() };
            }
        }
    }
    private float Volume => effectsVolume * (SettingsManager.Instance != null ? SettingsManager.Instance.SfxVolume : 1);
    private void Sound(AudioClip clip, Vector3 point)
    { if (clip == null || hitAudio == null) return; UpdateLocalAudio(); hitAudio.transform.position = point; hitAudio.PlayOneShot(clip, Volume); }
    public void RemoveRepelledPiece(int square, bool showEffects)
    {
        if (!pieces.TryGetValue(square, out var piece)) return;
        piece.root.gameObject.SetActive(false);
        pieces.Remove(square);
        if (!showEffects) return;
        Vector3 point = Square(square);
        Sound(stoneShatter, point);
        Burst(point);
    }
    private void Burst(Vector3 point)
    {
        if (impactPrefab != null)
        {
            var fx = Instantiate(impactPrefab, point, Quaternion.identity); fx.Play(); Destroy(fx.gameObject, 8); return;
        }
        var fxObject = new GameObject("Stone impact dust"); fxObject.transform.position = point + Up * CellSize * .05f;
        var ps = fxObject.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = false; main.duration = .15f; main.startLifetime = .65f;
        main.startSpeed = CellSize * 1.6f; main.startSize = CellSize * .065f;
        main.startColor = new Color(.55f, .48f, .36f); main.gravityModifier = .8f;
        var emission = ps.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, 32) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = CellSize * .22f;
        fxObject.transform.rotation = Quaternion.FromToRotation(Vector3.forward, Up);
        if (impactMaterial == null) impactMaterial = MakeMaterial(new Color(.55f, .48f, .36f));
        if (fragmentMesh == null)
        {
            var fragment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fragmentMesh = fragment.GetComponent<MeshFilter>().sharedMesh; fragment.SetActive(false); Destroy(fragment);
        }
        var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = impactMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = fragmentMesh;
        ps.Play(); Destroy(fxObject, 2);
    }
    private void OnDestroy()
    { foreach (var material in materials) if (material != null) Destroy(material); foreach (var mesh in bakedMeshes) if (mesh != null) Destroy(mesh); }
}
