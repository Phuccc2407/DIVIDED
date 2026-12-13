using UnityEngine;

public sealed class LivingChessTable : MonoBehaviour, IInteractable, IInteractablePrompt, IInteractableAvailability
{
    public LivingChessPuzzleManager puzzle;
    private readonly System.Collections.Generic.List<Outline> outlines = new System.Collections.Generic.List<Outline>();
    private Collider target;
    public void Initialize(LivingChessPuzzleManager manager)
    {
        puzzle = manager; target = GetComponent<Collider>();
        var board = puzzle.smallBoard;
        foreach (var renderer in board.grid.GetComponentsInChildren<MeshRenderer>(true))
        {
            // Only the board/base meshes; individual pieces have their own selection outline.
            if (renderer.bounds.size.magnitude < board.CellSize * 4f) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
            var outline = renderer.GetComponent<Outline>();
            if (outline == null) outline = renderer.gameObject.AddComponent<Outline>();
            outline.OutlineMode = Outline.Mode.OutlineVisible;
            outline.OutlineColor = new Color32(255, 239, 198, 255);
            outline.OutlineWidth = 10f; outline.enabled = false;
            outlines.Add(outline);
        }
    }
    private void LateUpdate()
    {
        var view = puzzle != null ? puzzle.GetComponent<LivingChessPlayerView>() : null;
        var player = view != null ? view.LocalPlayer : null;
        bool looking = CanInteract && view != null && !view.BoardOpen && puzzle.IsOperator(player)
            && !PlayerInputBlocker.IsBlocked && player.ViewCamera != null && target != null;
        if (looking)
        {
            var camera = player.ViewCamera.transform;
            var ray = new Ray(camera.position, camera.forward);
            looking = target.Raycast(ray, out var hit, 3.5f);
            if (looking && Physics.Raycast(ray, out var obstruction, hit.distance, ~0, QueryTriggerInteraction.Ignore))
                looking = obstruction.collider == target || obstruction.transform.IsChildOf(puzzle.smallBoard.grid);
        }
        Highlight(looking);
    }
    public bool CanInteract => puzzle != null && puzzle.Active;
    public string InteractionPrompt => "E: Use chess table";
    public void Interact()
    {
        if (!CanInteract) return;
        var view = puzzle.GetComponent<LivingChessPlayerView>();
        if (view != null) view.OpenBoard();
    }
    public void Highlight(bool state)
    { foreach (var outline in outlines) if (outline != null) outline.enabled = state; }
    private void OnDisable() { Highlight(false); }
}
