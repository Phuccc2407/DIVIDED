using System.Collections.Generic;
using TMPro;
using UnityEngine;

public sealed class GlassBridgeChangeSubjectButton : MonoBehaviour, IInteractable, IInteractablePrompt, IInteractableAvailability
{
    [SerializeField] private GlassBridgePuzzleManager puzzle;
    [SerializeField] private Color outlineColor = new Color(1f, .8f, .2f);
    [SerializeField, Range(0, 10)] private float outlineWidth = 4f;
    private readonly List<Outline> outlines = new List<Outline>();
    public GlassBridgePuzzleManager Puzzle => puzzle;
    public bool CanInteract => isActiveAndEnabled && puzzle != null && puzzle.CanChangeSubject;
    public string InteractionPrompt => "E: Change subject";
    private void Awake()
    {
        if (puzzle == null) puzzle = FindAnyObjectByType<GlassBridgePuzzleManager>();
        int layer = LayerMask.NameToLayer("Interactable");
        if (GetComponentsInChildren<Collider>(true).Length == 0) gameObject.AddComponent<BoxCollider>();
        if (layer >= 0)
        {
            gameObject.layer = layer;
            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.gameObject.layer = layer;
        }
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.GetComponent<TMP_Text>() != null) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            var outline = renderer.GetComponent<Outline>();
            if (outline == null) outline = renderer.gameObject.AddComponent<Outline>();
            outline.OutlineMode = Outline.Mode.OutlineVisible;
            outline.OutlineColor = outlineColor; outline.OutlineWidth = outlineWidth;
            outline.enabled = false; outlines.Add(outline);
        }
    }
    public bool IsWithinReach(Vector3 origin)
    {
        foreach (var collider in GetComponentsInChildren<Collider>())
            if (collider.enabled && (collider.ClosestPoint(origin) - origin).sqrMagnitude <= 3.5f * 3.5f) return true;
        return false;
    }
    public void Interact() { if (CanInteract) puzzle.RequestChangeSubject(puzzle.SelectionSession); }
    public void Highlight(bool state)
    { foreach (var outline in outlines) if (outline != null) outline.enabled = state && CanInteract; }
    private void Update() { if (!CanInteract) Highlight(false); }
    private void OnDisable() { Highlight(false); }
}
