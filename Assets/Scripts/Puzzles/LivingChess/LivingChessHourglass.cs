using UnityEngine;
using TMPro;

public sealed class LivingChessHourglass : MonoBehaviour, IInteractable, IInteractablePrompt, IInteractableAvailability
{
    private LivingChessPuzzleManager puzzle;
    private LivingChessBoard board;
    private Transform topSand, bottomSand, stream;
    private TextMeshPro display;
    private TMP_FontAsset clockFont;
    private Mesh sandMesh;
    private readonly System.Collections.Generic.List<Outline> outlines = new System.Collections.Generic.List<Outline>();
    private LivingChessPlayerView playerView;
    private Animator[] modelAnimators = System.Array.Empty<Animator>();
    public void Initialize(LivingChessPuzzleManager manager, LivingChessBoard view, Transform sceneModel = null)
    {
        puzzle = manager; board = view;
        playerView = puzzle.GetComponent<LivingChessPlayerView>();
        Transform interactionModel = sceneModel;
        if (sceneModel != null)
        {
            modelAnimators = sceneModel.GetComponentsInChildren<Animator>(true);
            foreach (var animator in modelAnimators)
            {
                if (animator.runtimeAnimatorController == null)
                { Debug.LogWarning("Hourglass has an Animator without a controller: " + animator.name, animator); continue; }
                animator.enabled = true;
                animator.applyRootMotion = false;
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 0;
            }
        }
        else if (puzzle.hourglassModelPrefab != null)
        {
            var model = Instantiate(puzzle.hourglassModelPrefab, transform, false);
            interactionModel = model.transform;
            model.transform.localPosition = puzzle.hourglassModelOffset;
            model.transform.localRotation = Quaternion.Euler(puzzle.hourglassModelRotation);
            model.transform.localScale = puzzle.hourglassModelScale;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        }
        else BuildDefaultModel();
        if (board == puzzle.smallBoard) BuildInteraction(interactionModel != null ? interactionModel : transform);
        var label = new GameObject("Clock display"); label.transform.SetParent(transform, false);
        label.transform.localPosition = puzzle.hourglassTextOffset;
        display = label.AddComponent<TextMeshPro>();
        if (puzzle.hudFont != null)
        {
            clockFont = TMP_FontAsset.CreateFontAsset(puzzle.hudFont);
            clockFont.name = "Chess clock digits";
            clockFont.TryAddCharacters("0123456789:", out _);
            display.font = clockFont;
        }
        display.fontSize = 3.5f;
        display.alignment = TextAlignmentOptions.Center;
        display.rectTransform.sizeDelta = new Vector2(3f, .6f);
        display.enableWordWrapping = false;
        display.color = Color.white;
        if (sceneModel != null) PositionSceneLabel(sceneModel);
        // World-space TMP uses depth testing, unlike the old always-visible TextMesh shader.
        display.gameObject.SetActive(false);
    }
    public bool CanInteract => puzzle != null && board == puzzle.smallBoard && puzzle.CanSwapRooms
        && playerView != null && !playerView.BoardOpen && puzzle.IsOperator(playerView.LocalPlayer);
    public string InteractionPrompt => "E: Swap chess rooms";

    public void Interact()
    {
        if (CanInteract) puzzle.RequestSwapRooms(puzzle.Session, puzzle.Revision);
    }

    public void Highlight(bool state)
    {
        foreach (var outline in outlines)
            if (outline != null) outline.enabled = state;
    }

    private void BuildInteraction(Transform model)
    {
        int layer = LayerMask.NameToLayer("Interactable");
        if (layer < 0) return;
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        Renderer body = null;
        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
            if (renderer.name.IndexOf("body", System.StringComparison.OrdinalIgnoreCase) >= 0) body = renderer;
            Mesh mesh = null;
            if (renderer is SkinnedMeshRenderer skin)
                mesh = skin.sharedMesh;
            else if (renderer.TryGetComponent<MeshFilter>(out var filter))
                mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable) continue;
            var outline = renderer.GetComponent<Outline>();
            if (outline == null) outline = renderer.gameObject.AddComponent<Outline>();
            outline.OutlineMode = Outline.Mode.OutlineVisible;
            outline.OutlineColor = new Color32(255, 239, 198, 255);
            outline.OutlineWidth = 6;
            outline.enabled = false;
            outlines.Add(outline);
        }

        if (body != null) bounds = body.bounds;
        var target = new GameObject("Swap rooms interaction");
        target.layer = layer;
        target.transform.SetParent(transform, true);
        target.transform.SetPositionAndRotation(bounds.center, Quaternion.identity);
        LivingChessBoard.SetWorldScale(target.transform, Vector3.one);
        var collider = target.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        collider.size = bounds.size + Vector3.one * .08f;
    }

    private void PositionSceneLabel(Transform model)
    {
        // Use the body rather than the wings, whose bounds grow during animation.
        Renderer body = null;
        foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            if (renderer.name.IndexOf("body", System.StringComparison.OrdinalIgnoreCase) >= 0) { body = renderer; break; }
        Bounds bounds = body != null ? body.bounds : new Bounds(model.position, Vector3.zero);
        if (body == null)
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
                if (renderer.GetComponent<TMP_Text>() == null) bounds.Encapsulate(renderer.bounds);
        float height = Mathf.Max(.1f, bounds.size.y);
        display.transform.position = new Vector3(bounds.center.x, bounds.max.y + height * .18f, bounds.center.z);
        display.transform.localScale = Vector3.one;
        display.fontSize = height * 1.5f;
        display.rectTransform.sizeDelta = new Vector2(height * 2f, height * .4f);
    }
    private void BuildDefaultModel()
    {
        var gold = board.MakeMaterial(new Color(.32f, .23f, .10f));
        var sand = board.MakeMaterial(new Color(.94f, .70f, .25f));
        Primitive("Lower frame", PrimitiveType.Cylinder, new Vector3(0, .04f, 0), new Vector3(.65f, .04f, .65f), gold);
        Primitive("Upper frame", PrimitiveType.Cylinder, new Vector3(0, 1.16f, 0), new Vector3(.65f, .04f, .65f), gold);
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.PI * .5f + Mathf.PI * .25f;
            Primitive("Frame column", PrimitiveType.Cylinder, new Vector3(Mathf.Cos(angle) * .29f, .6f, Mathf.Sin(angle) * .29f), new Vector3(.035f, .55f, .035f), gold);
        }
        sandMesh = Cone();
        topSand = Sand("Upper sand", sand); topSand.localPosition = new Vector3(0, .63f, 0);
        bottomSand = Sand("Lower sand", sand); bottomSand.localPosition = new Vector3(0, .09f, 0);
        stream = Primitive("Falling sand", PrimitiveType.Cylinder, new Vector3(0, .59f, 0), new Vector3(.012f, .28f, .012f), sand).transform;
    }
    private GameObject Primitive(string label, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(type); obj.name = label; Destroy(obj.GetComponent<Collider>());
        obj.transform.SetParent(transform, false); obj.transform.localPosition = position; obj.transform.localScale = scale;
        obj.GetComponent<Renderer>().sharedMaterial = material; return obj;
    }
    private Transform Sand(string label, Material material)
    {
        var obj = new GameObject(label); obj.transform.SetParent(transform, false);
        obj.AddComponent<MeshFilter>().sharedMesh = sandMesh; obj.AddComponent<MeshRenderer>().sharedMaterial = material;
        return obj.transform;
    }
    private static Mesh Cone()
    {
        const int sides = 20;
        var vertices = new Vector3[sides + 2]; var triangles = new int[sides * 6];
        vertices[0] = new Vector3(0, .45f, 0); vertices[1] = Vector3.zero;
        for (int i = 0; i < sides; i++) vertices[i + 2] = new Vector3(Mathf.Cos(i * Mathf.PI * 2 / sides) * .25f, 0, Mathf.Sin(i * Mathf.PI * 2 / sides) * .25f);
        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides + 2;
            triangles[i * 6] = 0; triangles[i * 6 + 1] = next; triangles[i * 6 + 2] = i + 2;
            triangles[i * 6 + 3] = 1; triangles[i * 6 + 4] = i + 2; triangles[i * 6 + 5] = next;
        }
        var mesh = new Mesh { name = "Hourglass sand" }; mesh.vertices = vertices; mesh.triangles = triangles; mesh.RecalculateNormals(); return mesh;
    }
    private static string TimeLabel(float time)
    { int value = Mathf.CeilToInt(Mathf.Max(0, time)); return (value / 60).ToString() + ":" + (value % 60).ToString("00"); }
    private void LateUpdate()
    {
        if (puzzle == null || display == null) return;
        bool animating = puzzle.Active && puzzle.Phase != LivingChessPhase.Ended
            && (puzzle.levels == null || puzzle.levels.CurrentLevelIndex == puzzle.levelIndex);
        foreach (var animator in modelAnimators)
            if (animator != null && animator.runtimeAnimatorController != null) animator.speed = animating ? 1 : 0;
        var player = playerView != null ? playerView.LocalPlayer : null;
        bool ownRoom = board == puzzle.largeBoard ? puzzle.IsPawn(player) : puzzle.IsOperator(player);
        bool visible = puzzle.Active && ownRoom && (puzzle.levels == null || puzzle.levels.CurrentLevelIndex == puzzle.levelIndex);
        display.gameObject.SetActive(visible);
        if (!visible) return;
        // Both human roles play White; the AI clock stays internal to the chess rules.
        float time = puzzle.DisplayTime(true);
        float fraction = Mathf.Clamp01(time / Mathf.Max(1, puzzle.minutesPerSide * 60));
        if (topSand != null) topSand.localScale = new Vector3(1, Mathf.Max(.01f, fraction), 1);
        if (bottomSand != null) bottomSand.localScale = new Vector3(1, Mathf.Max(.01f, 1 - fraction), 1);
        if (stream != null) stream.gameObject.SetActive(animating);
        display.text = TimeLabel(time);
        display.color = time <= 60 ? new Color(1, .3f, .2f) : Color.white;
        if (player != null && player.ViewCamera != null)
            display.transform.rotation = Quaternion.LookRotation(display.transform.position - player.ViewCamera.transform.position, Vector3.up);
    }
    private void OnDisable() => Highlight(false);
    private void OnDestroy()
    {
        foreach (var animator in modelAnimators) if (animator != null) animator.speed = 0;
        if (sandMesh != null) Destroy(sandMesh); if (clockFont != null) Destroy(clockFont);
    }
}
