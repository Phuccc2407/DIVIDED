using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Local presentation only; every peer receives the same authoritative chess move.
public sealed class LivingChessSurfaceEffects : MonoBehaviour
{
    private LivingChessBoard board;
    private Transform dragging;
    private ParticleSystem dust;
    private Material dustMaterial, crackMaterial;
    private Texture2D dustTexture;
    private readonly List<Crack> cracks = new List<Crack>();
    private readonly List<GameObject> splashes = new List<GameObject>();
    public void CreateFakeBlood(Vector3 point)
    {
        if (dust == null) CreateDust();
        splashes.RemoveAll(item => item == null);
        var root = new GameObject("Cartoon red capture splash"); root.transform.SetParent(transform, true);
        root.transform.position = point + board.Up * board.CellSize * .12f;
        root.transform.rotation = Quaternion.FromToRotation(Vector3.forward, board.Up);
        LivingChessBoard.SetWorldScale(root.transform, Vector3.one);
        var ps = root.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = false; main.playOnAwake = false; main.useUnscaledTime = true;
        main.duration = .1f; main.startLifetime = new ParticleSystem.MinMaxCurve(.4f, .85f);
        main.simulationSpace = ParticleSystemSimulationSpace.World; main.scalingMode = ParticleSystemScalingMode.Shape;
        main.startSpeed = new ParticleSystem.MinMaxCurve(board.CellSize * .8f, board.CellSize * 1.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(board.CellSize * .04f, board.CellSize * .09f);
        main.startColor = new Color(.9f, .025f, .06f, 1); main.gravityModifier = .65f; main.maxParticles = 40;
        var emission = ps.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, 32) });
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = board.CellSize * .15f;
        var color = ps.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .5f), new GradientAlphaKey(0, 1) }); color.color = gradient;
        var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = dustMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        splashes.Add(root); ps.Play(); Destroy(root, 2);
    }
    private sealed class Crack
    {
        public GameObject root;
        public Mesh mesh;
        public MeshRenderer renderer;
        public float created;
    }
    public void Initialize(LivingChessBoard view) { board = view; }
    private Material TransparentMaterial(Texture texture)
    {
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        // A Resources material keeps the particle shader available in player builds.
        var template = Resources.Load<Material>("ChessSurfaceEffects");
        var material = template != null ? new Material(template) : new Material(shader);
        material.name = "Chess surface effect"; material.renderQueue = 3000;
        material.SetTexture("_BaseMap", texture); material.SetTexture("_MainTex", texture);
        material.SetColor("_BaseColor", Color.white); material.SetColor("_Color", Color.white);
        material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 0);
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0); material.SetInt("_Cull", (int)CullMode.Off);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        return material;
    }
    private void CreateDust()
    {
        dustTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        dustTexture.name = "Soft chess dust"; dustTexture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[32 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float r = new Vector2((x - 15.5f) / 15.5f, (y - 15.5f) / 15.5f).magnitude;
            pixels[y * 32 + x] = new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - r), 2));
        }
        dustTexture.SetPixels(pixels); dustTexture.Apply();
        dustMaterial = TransparentMaterial(dustTexture);
        var root = new GameObject("Chess dragging dust"); root.transform.SetParent(transform, false);
        LivingChessBoard.SetWorldScale(root.transform, Vector3.one);
        dust = root.AddComponent<ParticleSystem>(); dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = dust.main; main.loop = true; main.playOnAwake = false; main.useUnscaledTime = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .65f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(board.CellSize * .04f, board.CellSize * .12f);
        main.startSize = new ParticleSystem.MinMaxCurve(board.CellSize * .06f, board.CellSize * .16f);
        main.startColor = new Color(.68f, .59f, .45f, .45f); main.maxParticles = 100;
        var emission = dust.emission; emission.rateOverTime = 0; emission.rateOverDistance = 22f / board.CellSize;
        var shape = dust.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = board.CellSize * .13f;
        var color = dust.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.8f, .12f), new GradientAlphaKey(0, 1) });
        color.color = gradient;
        var size = dust.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .6f, 1, 1.8f));
        var renderer = dust.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = dustMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
    }
    public void BeginDrag(Transform piece)
    {
        if (!board.dragDustEnabled) return;
        if (dust == null) CreateDust();
        dragging = piece;
        dust.transform.position = piece.position + board.Up * board.CellSize * .025f;
        dust.transform.rotation = Quaternion.FromToRotation(Vector3.forward, board.Up);
        dust.Play();
    }
    public void EndDrag()
    {
        dragging = null;
        if (dust != null) dust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
    public void CreateCrack(Vector3 point)
    {
        if (!board.temporaryCracksEnabled) return;
        if (cracks.Count >= 4) RemoveCrack(0);
        if (crackMaterial == null) crackMaterial = TransparentMaterial(Texture2D.whiteTexture);
        var vertices = new List<Vector3>(); var triangles = new List<int>();
        Vector3 up = board.Up, right = board.grid.TransformVector(board.fileStep).normalized;
        Vector3 forward = Vector3.Cross(up, right).normalized;
        // Seed by position: surface damage has the same silhouette on both peers.
        var random = new System.Random(Mathf.RoundToInt(point.x * 100) ^ Mathf.RoundToInt(point.z * 100) * 397);
        for (int ray = 0; ray < 8; ray++)
        {
            float angle = ray * Mathf.PI / 4 + (float)random.NextDouble() * .25f;
            Vector3 direction = right * Mathf.Cos(angle) + forward * Mathf.Sin(angle);
            Vector3 last = Vector3.zero;
            float length = board.CellSize * (.33f + (float)random.NextDouble() * .12f);
            for (int step = 1; step <= 3; step++)
            {
                Vector3 next = direction * length * step / 3 + right * ((float)random.NextDouble() - .5f) * board.CellSize * .045f;
                AddSegment(last, next, board.CellSize * .009f * (1.2f - step * .2f), up, vertices, triangles);
                if (step == 2)
                    AddSegment(next, next + direction * board.CellSize * .1f + Vector3.Cross(up, direction) * board.CellSize * .09f,
                        board.CellSize * .004f, up, vertices, triangles);
                last = next;
            }
        }
        var root = new GameObject("Temporary chess impact crack"); root.transform.position = point + up * board.CellSize * .006f;
        root.transform.SetParent(transform, true); LivingChessBoard.SetWorldScale(root.transform, Vector3.one);
        root.transform.rotation = Quaternion.identity;
        var mesh = new Mesh { name = "Chess impact fracture" }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
        var colors = new Color[vertices.Count]; for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
        mesh.colors = colors;
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = root.AddComponent<MeshRenderer>(); renderer.sharedMaterial = crackMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        cracks.Add(new Crack { root = root, mesh = mesh, renderer = renderer, created = Time.unscaledTime });
        UpdateCracks();
    }
    private static void AddSegment(Vector3 a, Vector3 b, float width, Vector3 up, List<Vector3> vertices, List<int> triangles)
    {
        Vector3 side = Vector3.Cross(up, b - a).normalized * width;
        int i = vertices.Count; vertices.Add(a - side); vertices.Add(a + side); vertices.Add(b + side); vertices.Add(b - side);
        triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }
    private void LateUpdate()
    {
        if (board == null) return;
        if (dragging != null && dust != null) dust.transform.position = dragging.position + board.Up * board.CellSize * .025f;
        UpdateCracks();
    }
    private void UpdateCracks()
    {
        for (int i = cracks.Count - 1; i >= 0; i--)
        {
            float age = Time.unscaledTime - cracks[i].created, lifetime = Mathf.Max(1, board.crackLifetime);
            if (age >= lifetime) { RemoveCrack(i); continue; }
            var block = new MaterialPropertyBlock();
            Color color = new Color(.14f, .10f, .065f, Mathf.Clamp01((lifetime - age) / Mathf.Min(2, lifetime)));
            block.SetColor("_BaseColor", color); block.SetColor("_Color", color); cracks[i].renderer.SetPropertyBlock(block);
        }
    }
    private void RemoveCrack(int index)
    { Destroy(cracks[index].root); Destroy(cracks[index].mesh); cracks.RemoveAt(index); }
    public void Clear()
    {
        EndDrag(); if (dust != null) dust.Clear();
        foreach (var splash in splashes) if (splash != null) Destroy(splash);
        splashes.Clear();
        for (int i = cracks.Count - 1; i >= 0; i--) RemoveCrack(i);
    }
    private void OnDisable() { Clear(); }
    private void OnDestroy()
    {
        Clear(); if (dust != null) Destroy(dust.gameObject);
        if (dustMaterial != null) Destroy(dustMaterial); if (crackMaterial != null) Destroy(crackMaterial);
        if (dustTexture != null) Destroy(dustTexture);
    }
}
